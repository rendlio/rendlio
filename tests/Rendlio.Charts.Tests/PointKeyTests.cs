using System.Reflection;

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
    public void What_points_say_of_themselves_is_kept_by_such_keys(Type owner, string field)
    {
        ArgumentNullException.ThrowIfNull(owner);
        owner.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).ShouldNotBeNull()
            .FieldType.GenericTypeArguments[0].ShouldBe(typeof(NumberKey));
    }
}
