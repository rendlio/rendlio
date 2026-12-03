using System.Globalization;

namespace Rendlio.Charts.Tests;

/// <summary>
/// Runs a body under a current culture that reads and writes numbers differently from the invariant
/// one, with a self-check that keeps it hostile.
/// </summary>
/// <remarks>
/// <para>
/// A <em>clone</em> of the invariant culture rather than a real one such as <c>de-DE</c>:
/// <c>InvariantGlobalization</c> is <see langword="true"/> repo-wide (<c>Directory.Build.props</c>)
/// and this project does not opt out, so every real culture name collapses to the invariant culture
/// and a test written against one would pass while asserting nothing. A clone needs no ICU data,
/// stays hostile, and behaves the same on this box and on the Linux runner. Same shape as
/// <c>tests/Rendlio.Render.Pdf.Tests/HostileCulture.cs</c> and
/// <c>tests/Rendlio.Harness/HostileNumberCulture.cs</c>, written locally because nothing
/// project-references either.
/// </para>
/// <para>
/// The self-check is the point: without it, "the reader is culture-independent" and "the culture was
/// never hostile" produce the same green.
/// </para>
/// <para>
/// The separators are chosen so a culture-sensitive <em>parse</em> fails rather than succeeding with
/// a different value: <c>NumberStyles.Float</c> admits no group separator, so a dot-grouped culture
/// reads <c>1234.5</c> as nothing at all, and a <c>!</c> negative sign does the same to <c>-27</c>.
/// A reader that leaked the ambient culture therefore states an absence where the file stated a
/// number — which is exactly the failure the suite beside this is written to name.
/// </para>
/// </remarks>
internal static class HostileCulture
{
    /// <summary>Runs <paramref name="body"/> with a comma-decimal current culture.</summary>
    /// <param name="body">The assertions to run.</param>
    internal static void Run(Action body) => Run<object?>(() =>
    {
        body();
        return null;
    });

    /// <summary>Runs <paramref name="body"/> with a comma-decimal current culture.</summary>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="body">The work to run.</param>
    /// <returns>What <paramref name="body"/> returned.</returns>
    internal static T Run<T>(Func<T> body)
    {
        ArgumentNullException.ThrowIfNull(body);

        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CommaDecimal();

            // Non-vacuity, asserted on every call rather than once: if a future runtime or a future
            // globalization setting stopped this culture from being hostile, every row that uses it
            // would go on passing while measuring nothing.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5");
            (-2.5).ToString(CultureInfo.CurrentCulture).ShouldBe("!2,5");
            1234.5.ToString("N1", CultureInfo.CurrentCulture).ShouldBe("1.234,5");

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>The hostile culture: comma decimals, dot groups, and unusual signs.</summary>
    /// <returns>The culture.</returns>
    private static CultureInfo CommaDecimal()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NegativeSign = "!";
        culture.NumberFormat.PositiveSign = "?";
        return culture;
    }
}
