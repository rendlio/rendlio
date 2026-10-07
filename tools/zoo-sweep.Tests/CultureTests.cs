using System.Globalization;

namespace ZooSweep.Tests;

/// <summary>
/// AT-46..AT-47 — the aggregate is a function of the population, not of the machine that swept it.
/// </summary>
/// <remarks>
/// <para>AT-28 already pins that two runs on one host agree. It cannot see the difference that
/// matters here, because both of its runs read the same
/// <see cref="CultureInfo.CurrentCulture"/>. Every number in the aggregate is formatted — group
/// separators in the counters, a decimal point in the timings, a percent sign in the shares — and
/// under <c>de-DE</c> a single unqualified <c>ToString</c> among them turns <c>1,506,431</c> into
/// <c>1.506.431</c>. The aggregate is a committed document quoted verbatim by FS-01 OPEN-9, so
/// that difference would land in the repo, and it would land only for whoever ran the sweep.</para>
/// <para>The map is checked alongside it for a second reason: it is what <c>--resume</c> reads
/// back. A counter written under one culture and parsed under another does not produce a
/// mangled report — <see cref="long.TryParse(string, IFormatProvider, out long)"/> returns false
/// and <c>OutcomeMap.Count</c> yields 0 — so the file silently loses its rows instead.</para>
/// <para><c>tr-TR</c> is the second culture only because it is a second one, configured
/// independently of <c>de-DE</c> over the same formatted surface. It is deliberately *not* here
/// for a Turkish case-fold hazard on the extension rule, because there is none to find on two
/// separate counts: <c>.xlsx</c> and <c>.xlsm</c> carry no <c>i</c> for the dotless fold to
/// reach, and <c>DatasetCensus</c> decides scope with
/// <see cref="StringComparison.OrdinalIgnoreCase"/> and tallies with
/// <see cref="string.ToLowerInvariant"/> anyway, so no culture reaches that decision. The
/// uppercase file below therefore pins something culture-independent — that scope selection
/// ignores case at all — which is worth pinning on its own terms.</para>
/// </remarks>
public sealed class CultureTests
{
    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void AT46_The_committed_aggregate_does_not_move_with_the_hosts_culture(string culture)
    {
        using TestDataset dataset = Population();

        SweepRun invariant = dataset.Sweep();
        SweepRun localised = Under(culture, dataset);

        localised.ExitCode.ShouldBe(invariant.ExitCode);
        Timeless(localised.Aggregate).ShouldBe(Timeless(invariant.Aggregate));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void AT47_The_map_a_resume_reads_back_does_not_move_with_the_hosts_culture(string culture)
    {
        using TestDataset dataset = Population();

        SweepRun invariant = dataset.Sweep();
        SweepRun localised = Under(culture, dataset);

        Untimed(localised).ShouldBe(Untimed(invariant));

        // Not a culture assertion (see the remarks): `.XLSX` reaches the battery because scope
        // selection is case-insensitive, so this population is four files under every culture
        // rather than three. It rides along here because this is where an uppercase name exists.
        localised.Field("SHOUTING.XLSX", "kind").ShouldBe("ParseOk");
        localised.Field("SHOUTING.XLSX", "class").ShouldBe("Xlsx");
    }

    /// <summary>
    /// A population with something in every formatted column: counters above a thousand
    /// separator, a terminal code, a non-terminal warning and a multi-sheet census.
    /// </summary>
    private static TestDataset Population() => TestDataset.Empty()
        .WithWorkbook("a-wide.xlsx", Wide())
        .WithWorkbook("b-multi.xlsx", """<row r="2"/><row r="1"/>""", """<row r="1"><c r="B1"/><c r="A1"/></row>""")
        .WithFixture("PARSE/worksheet-stream", "input.xlsx", "SHOUTING.XLSX")
        .WithFixture("PARSE/legacy-xls-cfb", "input.xlsx", "d-refused.xlsx");

    /// <summary>Enough rows that every counter in §8 crosses the group separator a culture would respell.</summary>
    private static string Wide() => string.Concat(
        Enumerable.Range(1, 1200).Select(static at => string.Create(
            CultureInfo.InvariantCulture,
            $"""<row r="{at}"><c r="A{at}"><v>{at}</v></c></row>""")));

    private static SweepRun Under(string culture, TestDataset dataset)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            ShouldBeARealCulture(CultureInfo.CurrentCulture);
            return dataset.Sweep();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>The aggregate with its one host-dependent section cut out.</summary>
    private static string Timeless(string aggregate)
    {
        int from = aggregate.IndexOf("## 7. Slowest files", StringComparison.Ordinal);
        int to = aggregate.IndexOf("## 8. FS-01 OPEN-9", StringComparison.Ordinal);
        from.ShouldBeGreaterThanOrEqualTo(0);
        to.ShouldBeGreaterThan(from);
        return string.Concat(aggregate.AsSpan(0, from), aggregate.AsSpan(to));
    }

    /// <summary>The map with its two millisecond columns blanked, which are the only host-dependent ones.</summary>
    private static string Untimed(SweepRun run)
    {
        string[] lines = run.Map.Split('\n');
        string[] headers = lines[0].Split('\t');
        int parse = Array.IndexOf(headers, "parse_ms");
        int census = Array.IndexOf(headers, "census_ms");
        parse.ShouldBeGreaterThanOrEqualTo(0);
        census.ShouldBeGreaterThanOrEqualTo(0);

        return string.Join('\n', lines.Select((line, at) =>
        {
            if (at == 0 || line.Length == 0)
            {
                return line;
            }

            string[] fields = line.Split('\t');
            fields[parse] = "-";
            fields[census] = "-";
            return string.Join('\t', fields);
        }));
    }

    private static void ShouldBeARealCulture(CultureInfo culture) =>
        1.5.ToString(culture).ShouldBe(
            "1,5",
            $"'{culture.Name}' carries invariant data — InvariantGlobalization is not switched off "
                + "for this project, so every culture assertion here would be vacuous.");
}
