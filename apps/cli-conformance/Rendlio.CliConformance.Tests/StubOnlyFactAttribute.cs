namespace Rendlio.CliConformance.Tests;

/// <summary>
/// A <see cref="FactAttribute"/> that skips its test — with the reason CONFORMANCE.md gives — when
/// <c>CLI_UNDER_TEST_KIND</c> says the binary under test is the real CLI.
/// </summary>
/// <remarks>
/// <para>Set at discovery time, which is the only place xUnit v2 lets a skip reason be computed:
/// <c>FactAttribute.Skip</c> is a settable property, so a derived attribute that assigns it in its
/// constructor reports the test as skipped with that string. No new package — <c>xunit</c> 2.9.3 is
/// what the root <c>Directory.Packages.props</c> pins, and adding a skippable-fact package would be
/// an M1-queue item first (apps/README.md, "Dependencies").</para>
/// <para>Discovery runs in this process, so reading the environment variable here is the same read
/// the tests themselves make.</para>
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class StubOnlyFactAttribute : FactAttribute
{
    /// <summary>Initialises the attribute.</summary>
    /// <param name="reason">
    /// Why the test has no subject on the real binary — a <see cref="RealLegGaps"/> constant. Taken
    /// as an argument rather than inferred so that every skip in this suite names the document that
    /// owes the answer, and so <see cref="RealLegRosterTests"/> can pin which reason each test
    /// claims.
    /// </param>
    public StubOnlyFactAttribute(string reason)
    {
        Reason = reason;
        Skip = RealLegGaps.SkipWhenTheBinaryIsReal(reason);
    }

    /// <summary>Why the test has no subject on the real binary.</summary>
    public string Reason { get; }
}
