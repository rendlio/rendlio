using System.Globalization;

namespace Rendlio.Harness;

/// <summary>
/// Runs a body under an ambient culture that formats numbers differently from the invariant one,
/// with a self-check that keeps it hostile.
/// </summary>
/// <remarks>
/// <para><b>Why this project has its own.</b>
/// <c>tests/Rendlio.NumberFormats.Tests/HostileCultures.cs</c> offers two cultures: this
/// comma-decimal clone, and real <c>tr-TR</c> for the casing class. Only the first half is wanted
/// here. A clone of the invariant culture needs no ICU data, so it stays hostile under the repo-wide
/// <c>InvariantGlobalization</c> (Directory.Build.props) — while <c>tr-TR</c> would silently
/// collapse to invariant and assert nothing unless this project opted out of it, which its other
/// suites have no reason to do. And there is nothing for the casing half to catch:
/// <see cref="MinimalPdf"/> writes coordinates, colour components, stream lengths and
/// cross-reference offsets, and cases nothing at all.</para>
/// <para><b>The self-check is the point.</b> The culture asserts its own hostility before the body
/// runs, so a clone that stopped being a clone fails here instead of passing vacuously — a
/// hostile-culture test with no self-check cannot tell "the code is culture-independent" from "the
/// culture was never hostile".</para>
/// <para><see cref="CultureInfo.CurrentCulture"/> is ambient to the execution context only, so a
/// concurrently running test collection is unaffected.</para>
/// </remarks>
internal static class HostileNumberCulture
{
    /// <summary>Runs <paramref name="body"/> with a comma-decimal current culture, then restores it.</summary>
    /// <typeparam name="T">The body's result.</typeparam>
    /// <param name="body">The body.</param>
    /// <returns>The body's result.</returns>
    internal static T Run<T>(Func<T> body)
    {
        ArgumentNullException.ThrowIfNull(body);

        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CommaDecimal();

            // Self-check: if the culture ever stops being hostile, every call below becomes a no-op.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5");
            (-2.5).ToString(CultureInfo.CurrentCulture).ShouldBe("!2,5");

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>A clone of the invariant culture with a comma decimal separator and foreign signs.</summary>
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
