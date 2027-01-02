using System.Reflection;
using Rendlio.Ir;
using Rendlio.Model;
using EngineTransform = Rendlio.Layout.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-12 §2, T19: numbers that a file can choose so that .NET gives them all one hash, or one place in a table, do not
/// stand in one list. What is counted is how many keys a table holds the new one against.
/// </summary>
public sealed class NumberKeyTests
{
    private const int Count = 16_000;

    /// <summary>A size .NET gives a table of so many keys.</summary>
    private const uint Places = 36_353;

    /// <summary>So many keys out of 16,000 never come to one of the places by chance.</summary>
    private const int ByChance = 20;

    /// <summary>What the compiler multiplies with between two members of a record.</summary>
    private const int Step = -1_521_134_295;

    [Fact]
    public void Numbers_whose_halves_give_one_hash_stand_apart()
    {
        double[] numbers = [.. Enumerable.Range(0x40F00000, Count).Select(static high => Number(high, high ^ 0x12345678))];

        Longest(numbers).ShouldBe(Count);
        Longest(numbers.Select(static number => new NumberKey(number))).ShouldBeLessThan(ByChance);
    }

    /// <summary>
    /// The lower half grows so that the first step of <see cref="HashCode"/> grows by one, and the upper half takes this back in
    /// the second. The start that each process chooses for itself does not come into it.
    /// </summary>
    [Fact]
    public void Numbers_that_the_seed_of_a_hash_code_does_not_part_stand_apart()
    {
        const uint third = 3_266_489_917;
        const uint fourth = 668_265_263;
        uint inverse = 1;
        for (int round = 0; round < 5; round++)
        {
            inverse *= 2 - (third * inverse);
        }

        (inverse * third).ShouldBe(1u);
        double[] numbers =
        [
            .. Enumerable.Range(0, Count).Select(at => Number(
                (int)(0x40000000 - ((uint)at * fourth * inverse)),
                (int)(0x12345678 + ((uint)at * (1u << 15) * inverse)))),
        ];

        Longest(numbers.Select(static number => new Halves(number))).ShouldBeGreaterThan(Count / 3);
        Longest(numbers.Select(static number => new NumberKey(number))).ShouldBeLessThan(ByChance);
    }

    [Fact]
    public void Whole_numbers_of_one_remainder_stand_apart()
    {
        int[] numbers = [.. Enumerable.Range(1, Count).Select(static at => (int)Places * at)];

        Longest(numbers).ShouldBe(Count);
        Longest(numbers.Select(static number => new NumberKey(number))).ShouldBeLessThan(ByChance);
    }

    [Fact]
    public void A_key_is_equal_where_its_number_is()
    {
        NumberKey[] zeros = [0.0, -0.0, 0];
        zeros.Distinct().Count().ShouldBe(1);
        new NumberKey(double.NaN).ShouldBe(new NumberKey(Number(0x7FF80000, 1)));
        new NumberKey(double.NaN).GetHashCode().ShouldBe(new NumberKey(Number(0x7FF80000, 1)).GetHashCode());
        new NumberKey(7).Equals((object)new NumberKey(7.0)).ShouldBeTrue();
        new NumberKey(7).Equals((object)7.0).ShouldBeFalse();
        new NumberKey(7).ShouldNotBe(new NumberKey(Math.BitIncrement(7.0)));
    }

    [Fact]
    public void Ranges_of_rules_stand_apart_whose_four_ends_have_one_sum()
    {
        // ((((top * Step) + bottom) * Step + left) * Step + right) * Step + list, which is how the compiler goes about it.
        CfIntervalIndex.Span[] spans = [.. Enumerable.Range(1, Count).Select(static at => new CfIntervalIndex.Span(at, -at * Step, 1, 9, 0))];

        Longest(spans.Select(static span => new Plain(span.RowLo, span.RowHi, span.ColLo, span.ColHi, span.List))).ShouldBe(Count);
        Longest(spans).ShouldBeLessThan(ByChance);
    }

    /// <summary>Of two letters each way, <c>a~</c> and <c>b_</c>, which a sum with 31 between the letters holds for one.</summary>
    [Fact]
    public void Ids_of_rules_stand_apart_that_a_sum_of_letters_makes_one()
    {
        string[] ids = [.. Enumerable.Range(0, Count).Select(static at => string.Concat(Enumerable.Range(0, 14).Select(bit => (at >> bit & 1) == 0 ? "a~" : "b_")))];

        ids.Select(static id => id.Aggregate(0, static (sum, letter) => unchecked((sum * 31) + letter))).Distinct().Count().ShouldBe(1);
        Longest(ids, CfTwinKey.IdComparer).ShouldBeLessThan(ByChance);
        CfTwinKey.IdComparer.GetHashCode("{AB-é}").ShouldBe(CfTwinKey.IdComparer.GetHashCode("{ab-é}"));
        Longest(Enumerable.Range(0, Count).Select(static at => string.Concat(Enumerable.Range(0, 14).Select(bit => (at >> bit & 1) == 0 ? 'é' : 'É'))), CfTwinKey.IdComparer)
            .ShouldBeLessThan(ByChance);
    }

    [Fact]
    public void Fonts_of_a_file_stand_apart_whose_sizes_have_one_hash() =>
        Longest(
            Enumerable.Range(0x40260001, Count).Select(static high => FontRecord.Default with { Name = "Calibri", SizePt = Number(high, high ^ 0x12345678) }),
            FontIndex.Look.Comparer).ShouldBeLessThan(ByChance);

    /// <summary>60,000 shapes with a shadow each took 261 seconds instead of six.</summary>
    [Fact]
    public void Looks_of_frames_stand_apart_whose_effects_places_or_boxes_have_one_sum()
    {
        var look = new FrameLook("ink", ShapeEffects.None, null, null, null, EngineTransform.Identity, new IrRect(0, 0, 9, 9), null, 1.0, 0, true, false);
        int[] firsts = [.. Enumerable.Range(1, Count)];
        Longest(firsts.Select(static first => new Plain(first, -first * Step, 0, 0, 0))).ShouldBe(Count);

        Longest(firsts.Select(first => look with { Effects = new ShapeEffects { Shadow = new ShapeShadow(null, 0, first, -first * Step) } }))
            .ShouldBeLessThan(ByChance);
        Longest(firsts.Select(first => look with { Effects = new ShapeEffects { InnerShadow = new ShapeShadow(null, 0, 0, 0, first, -first * Step) } }))
            .ShouldBeLessThan(ByChance);
        Longest(firsts.Select(first => look with { Effects = new ShapeEffects { Reflection = Mirrored(first, -first * Step) } })).ShouldBeLessThan(ByChance);
        Longest(firsts.Select(first => look with { Effects = new ShapeEffects { Light = new ShapeLight(LightRig.ThreePoint, first, -first * Step) } }))
            .ShouldBeLessThan(ByChance);
        Longest(firsts.Select(first => look with { Shadow = (uint)first, InnerShadow = (uint)(-first * Step) })).ShouldBeLessThan(ByChance);

        double[] numbers = [.. Enumerable.Range(0x40F00000, Count).Select(static high => Number(high, high ^ 0x12345678))];
        Longest(numbers.Select(number => look with { Box = look.Box with { X = number } })).ShouldBeLessThan(ByChance);
        Longest(numbers.Select(number => look with { Place = look.Place with { E = number } })).ShouldBeLessThan(ByChance);
        Longest(numbers.Select(number => look with { Scale = number })).ShouldBeLessThan(ByChance);
        (look with { Box = new IrRect(-0.0, 0, 9, 9) }).GetHashCode().ShouldBe(look.GetHashCode());

        static ShapeReflection Mirrored(int first, int second) => new(0, first, second, 0, 0, 0, 0, 0, RectangleAlignment.Bottom, true);
    }

    /// <summary>
    /// A distance is a whole number of 64 bits, and the reader takes any: of 768 such numbers below and above 2^62 a
    /// <see langword="double"/> makes one. 60,000 mirrored shapes in a file of 477 KB took 324 seconds instead of six.
    /// </summary>
    [Fact]
    public void Looks_of_frames_stand_apart_whose_distances_are_one_double()
    {
        const int side = 768;
        const long least = (1L << 62) - 256;
        Enumerable.Range(0, side).Select(static at => (double)(least + at)).Distinct().Count().ShouldBe(1);

        var look = new FrameLook("ink", ShapeEffects.None, null, null, null, EngineTransform.Identity, new IrRect(0, 0, 9, 9), null, 1.0, 0, true, false);
        (long First, long Second)[] pairs = [.. Enumerable.Range(0, Count).Select(static at => (least + (at / side), least + (at % side)))];
        (string Kind, Func<long, long, ShapeEffects> Of)[] kinds =
        [
            ("shadow", static (first, second) => new ShapeEffects { Shadow = new ShapeShadow(null, first, second, 0) }),
            ("inner shadow", static (first, second) => new ShapeEffects { InnerShadow = new ShapeShadow(null, first, second, 0) }),
            ("reflection", static (first, second) => new ShapeEffects
            {
                Reflection = new ShapeReflection(first, 0, 0, 0, 0, second, 0, 0, RectangleAlignment.Bottom, true),
            }),
            ("glow and soft edge", static (first, second) => new ShapeEffects { Glow = new ShapeGlow(null, first), SoftEdge = second }),
            ("bevel", static (first, second) => new ShapeEffects { Depth = new ShapeDepth(Bevel: new ShapeBevel(first, second, BevelPreset.Circle)) }),
        ];

        kinds.Where(kind => Longest(pairs.Select(pair => look with { Effects = kind.Of(pair.First, pair.Second) })) >= ByChance)
            .Select(static kind => kind.Kind).ShouldBeEmpty();
    }

    [Fact]
    public void Looks_of_letters_stand_apart_whose_lines_or_effects_have_one_sum()
    {
        int[] firsts = [.. Enumerable.Range(1, Count)];
        Longest(firsts.Select(static first => new LetterLook((uint)first, null, Rendlio.Model.ShapeLine.Empty with { Width = first, MiterLimit = -first * Step }, null)))
            .ShouldBeLessThan(ByChance);
        Longest(firsts.Select(static first => new LetterLook(0xFFu, null, null, new ShapeEffects { Shadow = new ShapeShadow(null, 0, first, -first * Step) })))
            .ShouldBeLessThan(ByChance);
    }

    [Fact]
    public void Bands_of_pages_and_lines_of_rows_stand_apart_that_have_one_sum()
    {
        int[] firsts = [.. Enumerable.Range(1, Count)];
        Longest(firsts.Select(static first => new PageBand(first, -first * Step))).ShouldBeLessThan(ByChance);
        Longest(firsts.Select(static first => new AutoHeightCell(first, -first * Step, true))).ShouldBeLessThan(ByChance);
    }

    /// <summary>
    /// The id of a number format is a whole number of the file, and is looked up for every cell of a table: 600,000 cells
    /// in 30,000 formats took nineteen seconds instead of five.
    /// </summary>
    [Fact]
    public void The_formats_of_a_tables_cells_are_kept_by_such_keys() =>
        typeof(TableTexts).GetField("_coloring", BindingFlags.Instance | BindingFlags.NonPublic).ShouldNotBeNull()
            .FieldType.GenericTypeArguments[0].ShouldBe(typeof(NumberKey));

    private static double Number(int high, int low) => BitConverter.Int64BitsToDouble(((long)high << 32) | (uint)low);

    private static int Longest<T>(IEnumerable<T> keys, IEqualityComparer<T>? comparer = null)
        where T : notnull =>
        keys.GroupBy(key => (uint)(comparer ?? EqualityComparer<T>.Default).GetHashCode(key) % Places).Max(static list => list.Count());

    /// <summary>Five whole numbers, with the hash the compiler makes.</summary>
    private readonly record struct Plain(int Top, int Bottom, int Left, int Right, int List);

    /// <summary>A number with the hash that .NET's <see cref="HashCode"/> makes of its two halves.</summary>
    private readonly record struct Halves(double Number)
    {
        public override int GetHashCode()
        {
            long bits = BitConverter.DoubleToInt64Bits(Number);
            return HashCode.Combine((int)bits, (int)(bits >> 32));
        }
    }
}
