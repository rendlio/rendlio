using System.Globalization;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// The two hostile ambient cultures this project's invariance tests run under, and the self-checks
/// that keep them hostile. One copy, because a second copy is a copy without the self-check — which
/// is the one thing that makes these runs mean anything.
/// </summary>
/// <remarks>
/// <para><b>Two cultures, because the two leak classes are different.</b> A clone of the invariant
/// culture carrying a comma decimal separator and foreign signs needs no ICU data and catches the
/// numeric class — a <c>ToString("R")</c>, a <c>double.TryParse</c> or an interpolated hole that
/// forgot its provider. Real <c>tr-TR</c> catches the casing class, which a clone cannot: under the
/// repo-wide <c>InvariantGlobalization</c> a cloned culture still cases like the invariant one, so a
/// <c>ToUpper()</c> written where <c>ToUpperInvariant()</c> belongs would be invisible. This test
/// project opts out of invariant globalization for exactly that half.</para>
/// <para><b>The self-checks are the point.</b> Each culture asserts its own hostility before the
/// body runs, so a project that lost the opt-out — or a clone that stopped being a clone — fails
/// here instead of passing vacuously. A hostile-culture test with no self-check cannot tell "the
/// code is culture-independent" from "the culture was never hostile".</para>
/// <para><see cref="CultureInfo.CurrentCulture"/> is ambient to the execution context only, so a
/// concurrently running test collection is unaffected.</para>
/// </remarks>
internal static class HostileCultures
{
    /// <summary>Runs <paramref name="body"/> with a comma-decimal current culture, then restores it.</summary>
    /// <typeparam name="T">The body's result.</typeparam>
    /// <param name="body">The body.</param>
    /// <returns>The body's result.</returns>
    internal static T InCommaDecimalCulture<T>(Func<T> body) =>
        In(CommaDecimalCulture(), body, static () =>
        {
            // Self-check: if the culture ever stops being hostile these tests become no-ops.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5");
            (-2.5).ToString(CultureInfo.CurrentCulture).ShouldBe("!2,5");
        });

    /// <summary>
    /// Runs <paramref name="body"/> under <c>tr-TR</c>, whose <c>i</c> uppercases to a dotted
    /// capital, then restores the culture.
    /// </summary>
    /// <typeparam name="T">The body's result.</typeparam>
    /// <param name="body">The body.</param>
    /// <returns>The body's result.</returns>
    internal static T InTurkishCulture<T>(Func<T> body) =>
        In(new CultureInfo("tr-TR"), body, static () =>
        {
            // Self-check: the whole point of this culture is that it cases differently. If the test
            // project ever loses its InvariantGlobalization opt-out, this fails instead of passing
            // vacuously.
            "white".ToUpper(CultureInfo.CurrentCulture).ShouldNotBe("WHITE");
            "white".ToUpperInvariant().ShouldBe("WHITE");
        });

    /// <summary>
    /// <see cref="InTurkishCulture{T}(Func{T})"/> for a body with nothing to return, so an assertion
    /// block does not have to end in a <c>return 0;</c> to satisfy the generic parameter.
    /// </summary>
    /// <param name="body">The body.</param>
    internal static void InTurkishCulture(Action body)
    {
        ArgumentNullException.ThrowIfNull(body);
        InTurkishCulture(() =>
        {
            body();
            return true;
        });
    }

    private static T In<T>(CultureInfo culture, Func<T> body, Action selfCheck)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            selfCheck();
            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>
    /// A clone of the invariant culture with a comma decimal separator and foreign signs. Needs no
    /// ICU data, and is hostile in exactly the way that matters — the same helper, for the same
    /// reason, as <c>IrCultureInvarianceTests</c>.
    /// </summary>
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
