using Rendlio.Recalc;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-11 §2.7's engine source, stated rather than inherited from the box a suite happens to run on.
/// </summary>
/// <remarks>
/// <para><b>Why a suite has to state it at all.</b> <c>RecalcCfExpressionEvaluator.Create</c> with no
/// factory composes FS-11 §4's native adapter, which probes FS-11 §5.3's
/// <c>runtimes/&lt;rid&gt;/native/</c> beneath the application base — and for a test host that is the
/// test assembly's own output directory. <c>src/Rendlio.Recalc/Rendlio.Recalc.csproj</c> copies
/// <c>artifacts/native/</c> there through every project that references it, and that directory is
/// git-ignored: it is <b>absent</b> on a fresh checkout and <b>present</b> in CI, whose
/// <c>build-test</c> job downloads the <c>native-shim</c> job's libraries into it before it builds.
/// A run that let the default composition decide would therefore assert one thing locally and
/// another on a runner, and <c>dotnet test rendlio.sln</c> would return a verdict that turns on
/// whether a container build had happened — which is the coupling that keeps
/// <c>native/native.sln</c> outside this solution in the first place (CONTRIBUTING.md, "Build &amp;
/// test").</para>
/// <para><b>So the rule for this assembly is: state the source, or assert something true in both
/// worlds.</b> <see cref="None"/> is the first; <c>RecalcCfExpressionEvaluatorContractTests</c>'s
/// guard on the shipped composition is the second.</para>
/// </remarks>
internal static class RecalcEngineSources
{
    /// <summary>
    /// FS-11 §2.7 (g) case 1 by construction: a factory that produces no engine, on any box.
    /// </summary>
    /// <remarks>
    /// It is <em>a</em> (g) case 1 and not the shipped one — the shipped one is an adapter whose
    /// probe found nothing, and its cause names the paths it looked in. Both refuse every rule that
    /// needs the engine, which is what makes this the right stand-in for a suite whose subject is
    /// the refusal rather than the probe.
    /// </remarks>
    internal static Func<IRecalcEngine?> None { get; } = static () => null;

    /// <summary>
    /// The cause <c>FormattingEvaluation</c> records for <see cref="None"/> — FS-11 §2.7 (g) case
    /// 1's <c>{detail}</c> for a factory that answered nothing.
    /// </summary>
    /// <remarks>
    /// Quoted rather than named because the string is a literal inside <c>Rendlio.Recalc</c> with no
    /// constant to read, and because it is the one thing this source is recognised by downstream: it
    /// describes the <em>call</em>, where the shipped detail describes the <em>build</em>.
    /// </remarks>
    internal const string NoneDetail = "the engine factory produced no engine";
}
