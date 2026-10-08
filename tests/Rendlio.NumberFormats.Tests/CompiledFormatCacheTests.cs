using System.Globalization;
using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §5's compile memo: what is in the key, that a hit is a hit, that the capacity holds, and
/// that eviction changes neither the program nor the diagnostics.
/// </summary>
public sealed class CompiledFormatCacheTests
{
    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    [Fact]
    public void The_same_key_returns_the_same_instance()
    {
        var engine = new NumberFormatEngine();

        CompiledFormat first = engine.Compile("0.00", CultureSpec.EnUs, date1904: false, Palette);
        CompiledFormat second = engine.Compile("0.00", CultureSpec.EnUs, date1904: false, Palette);

        second.ShouldBeSameAs(first);
        engine.CacheCount.ShouldBe(1);
    }

    [Fact]
    public void The_key_is_the_code_the_culture_tag_and_the_date_system()
    {
        var engine = new NumberFormatEngine();
        var other = new CultureSpec(
            "de-DE",
            ",",
            ".",
            [3],
            CultureSpec.EnUs.MonthNames,
            CultureSpec.EnUs.MonthAbbr,
            CultureSpec.EnUs.DayNames,
            CultureSpec.EnUs.DayAbbr,
            "AM",
            "PM");

        CompiledFormat baseline = engine.Compile("[h]:mm", CultureSpec.EnUs, date1904: false, Palette);

        engine.Compile("[h]:mm", CultureSpec.EnUs, date1904: true, Palette).ShouldNotBeSameAs(baseline);
        engine.Compile("[h]:mm", other, date1904: false, Palette).ShouldNotBeSameAs(baseline);
        engine.Compile("[h]:mm ", CultureSpec.EnUs, date1904: false, Palette).ShouldNotBeSameAs(baseline);
        engine.CacheCount.ShouldBe(4);

        // …and the date system really does change the program, which is why it is in the key.
        engine.Compile("[h]:mm", CultureSpec.EnUs, date1904: true, Palette)
            .Sections[0].Elapsed1904Negatable.ShouldBeTrue();
        baseline.Sections[0].Elapsed1904Negatable.ShouldBeFalse();
    }

    /// <summary>
    /// §5: the palette is workbook-constant, so it is deliberately not in the key. That is only
    /// sound because a cache instance belongs to one conversion — which this asserts by showing the
    /// stale colour a shared engine would hand back, so nobody "fixes" the omission later without
    /// reading the sentence that justifies it.
    /// </summary>
    [Fact]
    public void The_palette_is_not_in_the_key_because_the_cache_belongs_to_one_conversion()
    {
        var engine = new NumberFormatEngine();
        uint[] overridden = [.. Palette];
        overridden[2] = 0x123456FFu;

        engine.Compile("[Color3]0", CultureSpec.EnUs, date1904: false, Palette)
            .Sections[0].Color.ShouldBe(Palette[2]);
        engine.Compile("[Color3]0", CultureSpec.EnUs, date1904: false, overridden)
            .Sections[0].Color.ShouldBe(Palette[2]);

        // A second engine — a second conversion — resolves against the palette it was handed.
        new NumberFormatEngine().Compile("[Color3]0", CultureSpec.EnUs, date1904: false, overridden)
            .Sections[0].Color.ShouldBe(0x123456FFu);
    }

    [Fact]
    public void A_hit_returns_the_recorded_diagnostics_rather_than_losing_them()
    {
        // §5 "Caching vs diagnostics": the list is a function of the key, so a hit loses nothing.
        // Reporting once per key is the caller's job; the module keeps handing the list back.
        var engine = new NumberFormatEngine();

        for (int attempt = 0; attempt < 5; attempt++)
        {
            CompiledFormat compiled = engine.Compile("0;0;0;0;0", CultureSpec.EnUs, date1904: false, Palette);

            compiled.Diagnostics.Count.ShouldBe(1);
            compiled.Diagnostics[0].Code.ShouldBe(NumberFormatWarnings.InvalidFormatCode);
        }

        engine.CacheCount.ShouldBe(1);
    }

    [Fact]
    public void The_capacity_holds_and_eviction_is_silent()
    {
        var cache = new CompiledFormatCache(capacity: 8);
        for (int index = 0; index < 200; index++)
        {
            var key = new CompiledFormatKey(Code(index), CultureSpec.EnUs.Bcp47, Date1904: false);
            cache.TryGet(key, out _).ShouldBeFalse();
            cache.Add(key, Compile(Code(index)));
            cache.Count.ShouldBeLessThanOrEqualTo(8);
        }

        cache.Count.ShouldBeLessThanOrEqualTo(8);
        cache.Count.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Eviction_takes_the_least_recently_used_entries()
    {
        var cache = new CompiledFormatCache(capacity: 4);
        for (int index = 0; index < 4; index++)
        {
            cache.Add(Key(index), Compile(Code(index)));
        }

        // Touch entry 0 so it is the most recently used, then overflow the cache by one.
        cache.TryGet(Key(0), out _).ShouldBeTrue();
        cache.Add(Key(4), Compile(Code(4)));

        cache.Count.ShouldBeLessThanOrEqualTo(4);
        cache.TryGet(Key(0), out _).ShouldBeTrue(
            "the entry touched most recently must outlive the ones that were not");
        cache.TryGet(Key(1), out _).ShouldBeFalse(
            "the least recently used entry is the one eviction takes");
        cache.TryGet(Key(4), out _).ShouldBeTrue("the entry just added must still be there");
    }

    [Fact]
    public void A_recompile_after_an_eviction_returns_the_same_program_and_the_same_diagnostics()
    {
        // This is what makes the capacity output-neutral, and it is the premise of FS-12 §5's
        // no-override ruling: change the capacity and the rendered document is byte-identical.
        var engine = new NumberFormatEngine(cacheCapacity: 4);
        CompiledFormat before = engine.Compile("0;0;0;0;0", CultureSpec.EnUs, date1904: false, Palette);

        for (int index = 0; index < 40; index++)
        {
            engine.Compile(Code(index), CultureSpec.EnUs, date1904: false, Palette);
        }

        CompiledFormat after = engine.Compile("0;0;0;0;0", CultureSpec.EnUs, date1904: false, Palette);

        after.ShouldNotBeSameAs(before);
        CompiledFormats.Describe(after).ShouldBe(CompiledFormats.Describe(before));
    }

    [Fact]
    public void Concurrent_compiles_of_the_same_key_agree_and_leave_one_entry()
    {
        var engine = new NumberFormatEngine();
        var results = new CompiledFormat[64];

        Parallel.For(0, results.Length, index =>
            results[index] = engine.Compile("#,##0.00", CultureSpec.EnUs, date1904: false, Palette));

        // Compilation is pure, so a race produces equal programs; the memo keeps exactly one.
        foreach (CompiledFormat result in results)
        {
            result.ShouldBeSameAs(results[0]);
        }

        engine.CacheCount.ShouldBe(1);
    }

    [Fact]
    public void Concurrent_compiles_of_many_keys_stay_within_the_capacity()
    {
        var engine = new NumberFormatEngine(cacheCapacity: 32);

        Parallel.For(0, 2000, index =>
            engine.Compile(Code(index), CultureSpec.EnUs, date1904: false, Palette));

        engine.CacheCount.ShouldBeLessThanOrEqualTo(32);
        engine.CacheCount.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void The_capacity_defaults_to_the_number_FS_02_publishes()
    {
        NumberFormatLimits.CompiledFormatCacheCapacity.ShouldBe(10_000);
        NumberFormatLimits.FormatCodeLengthLimit.ShouldBe(255);
        Should.Throw<ArgumentOutOfRangeException>(static () => new CompiledFormatCache(0));
        Should.Throw<ArgumentOutOfRangeException>(static () => new CompiledFormatCache(-1));
    }

    private static CompiledFormatKey Key(int index) =>
        new(Code(index), CultureSpec.EnUs.Bcp47, Date1904: false);

    private static string Code(int index) =>
        "\"c" + index.ToString(CultureInfo.InvariantCulture) + "\"";

    private static CompiledFormat Compile(string code) =>
        NumberFormatCompiler.Compile(code, CultureSpec.EnUs, date1904: false, Palette);
}
