namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The <see cref="TheoryAttribute"/> counterpart of <see cref="StubOnlyFactAttribute"/>, for a
/// stub-only test whose cases come from <c>[InlineData]</c> or <c>[MemberData]</c>.
/// </summary>
/// <remarks>
/// A separate type because <see cref="TheoryAttribute"/> carries its own test-case discoverer:
/// <c>StubOnlyFactAttribute</c> on a data-driven method would discover one case with no arguments
/// and fail. <c>TheoryAttribute</c> derives from <see cref="FactAttribute"/>, so the skip mechanism
/// is the same one <see cref="StubOnlyFactAttribute"/> documents.
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class StubOnlyTheoryAttribute : TheoryAttribute
{
    /// <summary>Initialises the attribute.</summary>
    /// <param name="reason">
    /// Why the test has no subject on the real binary — a <see cref="RealLegGaps"/> constant.
    /// </param>
    public StubOnlyTheoryAttribute(string reason)
    {
        Reason = reason;
        Skip = RealLegGaps.SkipWhenTheBinaryIsReal(reason);
    }

    /// <summary>Why the test has no subject on the real binary.</summary>
    public string Reason { get; }
}
