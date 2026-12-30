namespace Rendlio.Analyzers;

/// <summary>
/// FS-12 §13's scope rule: the RENDLIO rules are enforced on every <c>Rendlio.*</c> project except
/// test projects and <c>Rendlio.Harness</c>.
/// </summary>
/// <remarks>
/// <para>The primary gate is the wiring: <c>src/Directory.Build.props</c> attaches the analyzers to
/// projects under <c>src/</c> and nowhere else, so nothing in <c>tests/</c> or <c>tools/</c> loads
/// them at all. This type is the second half — if the package is ever referenced from a test
/// project, the two exemptions §13 spells out by name still hold rather than failing a build the FS
/// exempts.</para>
/// <para>Those two are all this type knows about: the <c>.Tests</c> suffix every test project in the
/// repo carries, and <c>Rendlio.Harness</c>. <c>tests/Rendlio.Fuzz</c> is neither, and it does not
/// need to be — the <c>src/</c>-only wiring already keeps it out of reach. Referencing this package
/// from there would need an exemption row in FS-12 §13 first; do not widen the list here to make it
/// build.</para>
/// <para>The decision is made from the assembly name because that is what an analyzer can see. Every
/// project under <c>src/</c> — the only tree the analyzers are wired into — leaves
/// <c>AssemblyName</c> at its project name, so <c>Rendlio.Ooxml</c> the project and
/// <c>Rendlio.Ooxml</c> the assembly are the same string. Outside <c>src/</c> that no longer holds:
/// the harness CLI project <c>tests/Rendlio.Harness.Cli</c> builds as <c>harness</c>, which FS-13 §7
/// is written against, and every tool under <c>tools/</c> does the same. None of them is a
/// <c>Rendlio.*</c> assembly, so none reaches the exemption list below — which is the outcome FS-12
/// §13 wants and not a gap in it.</para>
/// </remarks>
internal static class RendlioScope
{
    /// <summary>
    /// The family name alone, which carries no dot-suffix. No assembly has it, and one that did would be
    /// in scope.
    /// </summary>
    private const string Facade = "Rendlio";

    private const string EnginePrefix = "Rendlio.";

    /// <summary>Every test project in the repo is named <c>&lt;module&gt;.Tests</c>.</summary>
    private const string TestSuffix = ".Tests";

    /// <summary>FS-13's corpus/oracle harness, exempted by name in FS-12 §13.</summary>
    private const string Harness = "Rendlio.Harness";

    /// <summary>
    /// Whether the RENDLIO rules apply to the assembly under compilation.
    /// </summary>
    /// <param name="assemblyName">
    /// <see cref="Microsoft.CodeAnalysis.Compilation.AssemblyName"/>. Null or empty for a
    /// compilation with no assembly identity, which is nothing this repo builds.
    /// </param>
    internal static bool IsEnforced(string? assemblyName)
    {
        // Spelled out rather than string.IsNullOrEmpty: netstandard2.0's overload carries no
        // [NotNullWhen(false)], so the shorter form leaves the compiler unable to see that
        // assemblyName is non-null below and needs a `!` on every use.
        if (assemblyName is null || assemblyName.Length == 0)
        {
            return false;
        }

        bool isRendlio = string.Equals(assemblyName, Facade, StringComparison.Ordinal)
            || assemblyName.StartsWith(EnginePrefix, StringComparison.Ordinal);

        return isRendlio
            && !assemblyName.EndsWith(TestSuffix, StringComparison.Ordinal)
            && !string.Equals(assemblyName, Harness, StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether the assembly under compilation is one of the two FS-12 §13 allows to declare
    /// <c>DllImport</c>/<c>LibraryImport</c>: <c>Rendlio.Text</c> (Skia/HarfBuzz) and
    /// <c>Rendlio.Recalc</c> (the FS-11 §5 shim ABI).
    /// </summary>
    internal static bool AllowsNativeInterop(string? assemblyName) =>
        string.Equals(assemblyName, "Rendlio.Text", StringComparison.Ordinal)
        || string.Equals(assemblyName, "Rendlio.Recalc", StringComparison.Ordinal);

    /// <summary>
    /// Whether a type outside those two assemblies is the one FS-12 §13 lets declare a P/Invoke:
    /// <c>Rendlio.Engine</c>'s <c>NativeFile</c>, which asks the operating system which file a path
    /// leads to and whether that file may be replaced. By the type's full name and its assembly's, so
    /// that nothing else in the engine gains the right with it.
    /// </summary>
    /// <param name="assemblyName">The assembly under compilation.</param>
    /// <param name="typeName">The full name of the type that declares the P/Invoke.</param>
    internal static bool AllowsNativeInterop(string? assemblyName, string? typeName) =>
        string.Equals(assemblyName, "Rendlio.Engine", StringComparison.Ordinal)
        && string.Equals(typeName, "Rendlio.Engine.NativeFile", StringComparison.Ordinal);
}
