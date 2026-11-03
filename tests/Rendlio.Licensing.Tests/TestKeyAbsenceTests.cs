using System.Reflection;
using System.Text;

namespace Rendlio.Licensing.Tests;

/// <summary>
/// FS-15 §3 rule 5's shipping rule, measured: "Release builds MUST NOT contain the test key — CI
/// asserts its absence in the shipped assembly bytes."
/// </summary>
/// <remarks>
/// <para>
/// <strong>It asserts something stronger than the rule asks.</strong> The rule names release
/// builds; this scans whichever build of <c>Rendlio.Licensing</c> the suite is running against —
/// Debug locally, Release in CI, where <c>build.yml</c> builds and tests with <c>-c Release</c>. It
/// can afford to, because the test key is not conditionally compiled out of the engine: it lives in
/// this assembly and travels into the algorithm as an argument, so no configuration of the engine
/// has ever held it. A design that omitted it from Release alone would have made this test true in
/// CI and false here, and a rule only one machine can check is a rule nobody checks.
/// </para>
/// <para>
/// <strong>Two controls, because a byte scan that finds nothing proves nothing on its own.</strong>
/// The same scan is run for the production key against the same file, and for the test key against
/// this assembly. If either control stopped finding its needle — a compiler that stopped emitting
/// string literals, an encoding this scan does not look for, a path that resolved to the wrong
/// file — the absence result would be worthless, and the controls are what say so.
/// </para>
/// </remarks>
public sealed class TestKeyAbsenceTests
{
    /// <summary>The shipped engine assembly holds no part of the test key.</summary>
    /// <param name="material">A piece of the test key's material.</param>
    [Theory]
    [InlineData(TestKeys.Kid)]
    [InlineData(TestKeys.X)]
    [InlineData(TestKeys.Y)]
    [InlineData(TestKeys.D)]
    public void The_engine_assembly_holds_no_test_key_material(string material) =>
        Assert.False(
            Holds(EngineBytes.Value, material),
            $"'{material}' is in {Location(typeof(TrustedKeys).Assembly)}. FS-15 §3 rule 5: the "
            + "test key must not be in a shipped build. It reaches the verifier as an argument "
            + "from the test assembly — nothing in src/ should name it.");

    /// <summary>
    /// Control: the same scan finds the production key in that same file.
    /// </summary>
    /// <remarks>
    /// Without this, an absence result would also be produced by a scan looking in the wrong file,
    /// for the wrong encoding, or for a string the compiler had folded away.
    /// </remarks>
    [Fact]
    public void The_engine_assembly_holds_the_production_key()
    {
        EmbeddedKey production = TrustedKeys.All[0];

        Assert.True(Holds(EngineBytes.Value, production.Kid), production.Kid);
        Assert.True(Holds(EngineBytes.Value, production.X), "x");
        Assert.True(Holds(EngineBytes.Value, production.Y), "y");
    }

    /// <summary>
    /// Control: the test key is in this assembly, which is where FS-15 §3 rule 5 puts it.
    /// </summary>
    /// <param name="material">A piece of the test key's material.</param>
    [Theory]
    [InlineData(TestKeys.Kid)]
    [InlineData(TestKeys.X)]
    [InlineData(TestKeys.Y)]
    [InlineData(TestKeys.D)]
    public void This_assembly_holds_the_test_key_material(string material) =>
        Assert.True(
            Holds(File.ReadAllBytes(Location(typeof(TestKeyAbsenceTests).Assembly)), material),
            $"'{material}' is not in the test assembly, so the absence scan next door is looking "
            + "for something no compiler emits and its result means nothing.");

    /// <summary>The bytes of the engine assembly under test, read once.</summary>
    private static class EngineBytes
    {
        internal static readonly byte[] Value = File.ReadAllBytes(Location(typeof(TrustedKeys).Assembly));
    }

    /// <summary>
    /// Whether a byte image contains the text, in either encoding an assembly stores strings in.
    /// </summary>
    /// <param name="image">The assembly's bytes.</param>
    /// <param name="text">The text to look for.</param>
    /// <returns><see langword="true"/> when the text appears.</returns>
    /// <remarks>
    /// UTF-16 is where a string literal ends up — the metadata user-string heap — and UTF-8 covers
    /// the other places a value can travel: a metadata name, an embedded resource, a constant
    /// blob. Both are searched so that moving the key from a literal to some other slot would not
    /// slip past.
    /// </remarks>
    private static bool Holds(byte[] image, string text) =>
        image.AsSpan().IndexOf(Encoding.Unicode.GetBytes(text)) >= 0
        || image.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0;

    /// <summary>The file an assembly was loaded from.</summary>
    /// <param name="assembly">The assembly.</param>
    /// <returns>Its path on disk.</returns>
    private static string Location(Assembly assembly)
    {
        string location = assembly.Location;

        // Empty for a single-file or in-memory host. The suite does not run that way, and if it
        // ever did this test would silently pass on a file it never opened.
        Assert.False(
            string.IsNullOrEmpty(location),
            $"'{assembly.GetName().Name}' reports no location, so its bytes cannot be scanned.");

        return location;
    }
}
