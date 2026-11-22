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
/// here — there is nothing for the casing half to catch, because <see cref="MinimalPdf"/> writes
/// coordinates, colour components, stream lengths and cross-reference offsets, and cases nothing at
/// all.</para>
/// <para><b>A clone, and it stays a clone whatever the globalization switch says.</b> This project
/// sets <c>InvariantGlobalization=false</c> (the csproj says why: FS-13 §3 step 5a asks for Unicode
/// NFC, which invariant mode does not perform), so unlike the rest of the tree a real culture name
/// here <em>would</em> resolve to real ICU data and would be hostile. The clone is kept anyway,
/// because it is hostile under both settings and this helper's job is to be hostile rather than to
/// be a particular locale: a suite whose guard depended on the switch would go quietly vacuous the
/// day the switch moved back. Everywhere else in the tree the clone is <em>forced</em> rather than
/// preferred — <c>tests/Rendlio.Render.Pdf.Tests/HostileCulture.cs</c> and
/// <c>Rendlio.Render.Png.Tests.PngNamePatternSubstitutionTests</c> both say so, and both remain
/// right about their own assemblies.</para>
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
