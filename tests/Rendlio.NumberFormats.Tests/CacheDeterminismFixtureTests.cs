using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// <c>spec/fixtures/NUM/cache-determinism</c> at compile tier: 10 001 distinct format codes — one
/// past FS-02 §5's capacity — compiled twice and from many threads. Output stable, cache bounded,
/// memory bounded.
/// </summary>
/// <remarks>
/// The fixture's second tier is the pipeline's (a byte-identical PDF across two runs with
/// <c>--deterministic</c>) and lives in <c>Rendlio.Cli.Tests.CacheDeterminismSweepFixtureTests</c>,
/// which is downstream of this project's whole reference graph; the fixture's README records both
/// tiers and what each one adds. This one is the memo's own: bytes, entries and programs, with no
/// document anywhere in it.
/// </remarks>
public sealed class CacheDeterminismFixtureTests
{
    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    [Fact]
    public void The_fixture_carries_one_more_code_than_the_cache_holds()
    {
        // The boundary is the point of the fixture: at the capacity nothing is evicted, and the
        // eviction path would never run.
        NumFixtures.CacheDeterminismCodes.Count.ShouldBe(NumberFormatLimits.CompiledFormatCacheCapacity + 1);
        NumFixtures.CacheDeterminismCodes.Distinct(StringComparer.Ordinal).Count()
            .ShouldBe(NumFixtures.CacheDeterminismCodes.Count);
        NumFixtures.CacheDeterminismCodes.ShouldAllBe(
            static code => code.Length <= NumberFormatLimits.FormatCodeLengthLimit);
    }

    [Fact]
    public void Two_runs_over_the_whole_fixture_produce_identical_output()
    {
        string[] first = RenderAll();
        string[] second = RenderAll();

        second.ShouldBe(first);

        // Not merely stable — right. Each code is a quoted literal, so the rendering is the literal.
        for (int index = 0; index < first.Length; index++)
        {
            first[index].ShouldBe("c" + index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [Fact]
    public void The_cache_stays_within_its_capacity_across_the_whole_fixture()
    {
        var engine = new NumberFormatEngine();

        foreach (string code in NumFixtures.CacheDeterminismCodes)
        {
            engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette);
            engine.CacheCount.ShouldBeLessThanOrEqualTo(NumberFormatLimits.CompiledFormatCacheCapacity);
        }

        engine.CacheCount.ShouldBeLessThanOrEqualTo(NumberFormatLimits.CompiledFormatCacheCapacity);

        // Bounded, not empty: an eviction pass that cleared the cache would satisfy the cap and
        // defeat the memo.
        engine.CacheCount.ShouldBeGreaterThan(NumberFormatLimits.CompiledFormatCacheCapacity / 2);
    }

    [Fact]
    public void A_second_pass_over_the_same_codes_recompiles_to_the_same_programs()
    {
        // §5's eviction is output-neutral, which is only true if a recompile of an evicted key
        // yields the same program. The first ten codes are the ones eviction reached.
        var engine = new NumberFormatEngine();
        foreach (string code in NumFixtures.CacheDeterminismCodes)
        {
            engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette);
        }

        foreach (string code in NumFixtures.CacheDeterminismCodes.Take(10))
        {
            CompiledFormats.Describe(engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette))
                .ShouldBe(CompiledFormats.Describe(
                    NumberFormatCompiler.Compile(code, CultureSpec.EnUs, date1904: false, Palette)));
        }
    }

    [Fact]
    public void The_same_codes_across_threads_produce_the_same_strings_as_one_thread()
    {
        string[] sequential = RenderAll();
        var engine = new NumberFormatEngine();
        string[] concurrent = new string[NumFixtures.CacheDeterminismCodes.Count];

        Parallel.For(0, concurrent.Length, index =>
        {
            CompiledFormat compiled = engine.Compile(
                NumFixtures.CacheDeterminismCodes[index],
                CultureSpec.EnUs,
                date1904: false,
                Palette);
            concurrent[index] = Text(engine.Format(CellValue.ForNumber(1234.5), compiled));
        });

        concurrent.ShouldBe(sequential);
        engine.CacheCount.ShouldBeLessThanOrEqualTo(NumberFormatLimits.CompiledFormatCacheCapacity);
    }

    /// <summary>
    /// The memo is what keeps the working set bounded, so the assertion is on entries rather than on
    /// bytes: a byte threshold would be a flaky assertion about the host's collector. One live
    /// engine holds at most the capacity's worth of programs however many codes it has seen, and the
    /// codes themselves are the caller's memory, not the engine's.
    /// </summary>
    [Fact]
    public void Memory_is_bounded_by_the_capacity_rather_than_by_the_number_of_codes()
    {
        var engine = new NumberFormatEngine();

        for (int pass = 0; pass < 3; pass++)
        {
            foreach (string code in NumFixtures.CacheDeterminismCodes)
            {
                engine.Compile(code, CultureSpec.EnUs, date1904: false, Palette);
            }

            engine.CacheCount.ShouldBeLessThanOrEqualTo(NumberFormatLimits.CompiledFormatCacheCapacity);
        }
    }

    private static string[] RenderAll()
    {
        var engine = new NumberFormatEngine();
        string[] output = new string[NumFixtures.CacheDeterminismCodes.Count];
        for (int index = 0; index < output.Length; index++)
        {
            CompiledFormat compiled = engine.Compile(
                NumFixtures.CacheDeterminismCodes[index],
                CultureSpec.EnUs,
                date1904: false,
                Palette);
            compiled.Diagnostics.ShouldBeEmpty(NumFixtures.CacheDeterminismCodes[index]);
            output[index] = Text(engine.Format(CellValue.ForNumber(1234.5), compiled));
        }

        return output;
    }

    private static string Text(FormatResult result) =>
        string.Concat(result.Segments.OfType<OutText>().Select(static segment => segment.Text));
}
