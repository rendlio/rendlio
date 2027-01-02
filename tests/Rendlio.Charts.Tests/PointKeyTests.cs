using System.Reflection;
using Rendlio.Model;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-12 §2, T19: which point a <c>c:dPt</c> or a <c>c:dLbl</c> is about is any whole number the file likes, so what they
/// say is kept by keys whose hash the file cannot choose: twenty series of 30,000 such points took 28 seconds instead of
/// seven.
/// </summary>
public sealed class PointKeyTests
{
    [Theory]
    [InlineData(typeof(SeriesLabels), "_points")]
    [InlineData(typeof(SeriesLabels), "_formats")]
    [InlineData(typeof(SeriesLabels), "_cells")]
    [InlineData(typeof(SeriesLabels), "_markers")]
    [InlineData(typeof(PlottedSeries), "<PointLooks>k__BackingField")]
    [InlineData(typeof(LineLook), "<Points>k__BackingField")]
    public void What_points_say_of_themselves_is_kept_by_such_keys(Type owner, string field)
    {
        ArgumentNullException.ThrowIfNull(owner);
        owner.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).ShouldNotBeNull()
            .FieldType.GenericTypeArguments[0].ShouldBe(typeof(NumberKey));
    }

    /// <summary>
    /// What is counted is how many keys a table holds the new one against: 100,000 bars with a cut picture each took 108
    /// seconds instead of six.
    /// </summary>
    [Fact]
    public void Pictures_and_gradients_stand_apart_whose_numbers_have_one_sum()
    {
        // What the compiler multiplies with between two members of a record, and a size .NET gives a table of so many keys.
        const int step = -1_521_134_295;
        const int places = 36_353;
        int[] firsts = [.. Enumerable.Range(1, 16_000)];
        double[] numbers = [.. firsts.Select(static at => 0x40F00000L + at).Select(static high => BitConverter.Int64BitsToDouble((high << 32) | (high ^ 0x12345678)))];
        numbers.Select(static number => number.GetHashCode()).Distinct().Count().ShouldBe(1);
        firsts.Select(static first => (first * step) + (-first * step)).Distinct().Count().ShouldBe(1);

        var picture = new ChartPicture("xl/media/image1.png", null, null, null, null, false);
        var tile = new ChartPictureTile(0, 0, 1, 1, "tl");
        GradientStop[] stops = [];
        object[][] kinds =
        [
            [.. firsts.Select(first => picture with { Crop = new PictureCrop(0, 0, first, -first * step) })],
            [.. firsts.Select(first => picture with { FillRect = new GradientRectangle(0, 0, first, -first * step) })],
            [.. firsts.Select(first => picture with { Alpha = first * places })],
            [.. numbers.Select(number => picture with { StackUnit = number })],
            [.. numbers.Select(number => picture with { Tile = tile with { OffsetXPt = number } })],
            [.. numbers.Select(number => picture with { Tile = tile with { ScaleY = number } })],
            [.. firsts.Select(first => new ChartGradient(stops, null, new GradientRectangle(0, 0, first, -first * step)))],
            [.. firsts.Select(first => new ChartGradient(stops, new GradientShading.Linear(first * places, false), null))],
        ];

        // So many keys out of 16,000 never come to one of the places by chance.
        kinds.Select(static keys => keys.GroupBy(static key => (uint)key.GetHashCode() % places).Max(static list => list.Count())).ShouldAllBe(static longest => longest < 20);
        (picture with { StackUnit = 0.0 }).GetHashCode().ShouldBe((picture with { StackUnit = -0.0 }).GetHashCode());
    }
}
