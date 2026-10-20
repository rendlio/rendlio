namespace Rendlio.Playground.Cleanup.Tests;

/// <summary>
/// A <see cref="FactAttribute"/> that skips its test — with the command that fixes it — when no
/// Azurite answers.
/// </summary>
/// <remarks>
/// <para>Set at discovery time, which is the only place xUnit v2 lets a skip reason be computed:
/// <c>FactAttribute.Skip</c> is a settable property, so a derived attribute that assigns it in its
/// constructor reports the test as skipped with that string. No new package — <c>xunit</c> 2.9.3 is
/// what the root <c>Directory.Packages.props</c> pins, and a skippable-fact package would be an
/// M1-queue item first (apps/README.md, "Dependencies"). The same mechanism, for the same reason,
/// as the conformance suite's <c>StubOnlyFactAttribute</c>.</para>
/// <para>Discovery runs in this process, so the probe here is the same probe the tests themselves
/// would make; <see cref="Azurite.SkipReason"/> caches it for the run.</para>
/// <para>A skip is not permission to have no coverage: <see cref="StorageCoverageTests"/> turns one
/// into a failure wherever <see cref="Azurite.RequireStorageKey"/> is set.</para>
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class AzuriteFactAttribute : FactAttribute
{
    /// <summary>Initialises the attribute, skipping the test if no emulator answered.</summary>
    public AzuriteFactAttribute()
    {
        Skip = Azurite.SkipReason;
    }
}
