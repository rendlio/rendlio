using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace Rendlio.Tools.ZooSweep;

/// <summary>
/// Reduces a crash to the identity two crashes share when they are the same bug: the exception
/// type plus the top few engine frames, by declaring type and method name only.
/// </summary>
/// <remarks>
/// <para>Line numbers, IL offsets and file paths are deliberately left out. A signature is what
/// the aggregate deduplicates by and what a filed work item is titled with, so it has to survive
/// an unrelated edit to the same file — and a file path would put the build machine's directory
/// layout into a committed document.</para>
/// <para>Frames outside <c>Rendlio.</c> are skipped until an engine frame is found: a crash that
/// surfaces as, say, an <c>ArgumentOutOfRangeException</c> thrown inside a BCL collection is a
/// defect at the engine frame that called it, and grouping every such crash under
/// <c>List&lt;T&gt;.get_Item</c> would merge unrelated bugs. When no engine frame exists at all,
/// the outermost frame is used and the signature says so.</para>
/// </remarks>
internal static class ExceptionSignature
{
    /// <summary>How many engine frames a signature carries.</summary>
    internal const int FrameCount = 3;

    private const string EngineNamespacePrefix = "Rendlio.";

    /// <summary>Builds the signature of one crash.</summary>
    /// <param name="exception">The exception that escaped the guarded surface.</param>
    /// <returns>A single line, safe to commit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is null.</exception>
    internal static string Of(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        // The innermost exception is the one that names the defect; an AggregateException or a
        // TypeInitializationException wrapping it says only that something below went wrong.
        Exception root = Unwrap(exception);

        var builder = new StringBuilder(root.GetType().FullName ?? root.GetType().Name);
        List<string> frames = Frames(root);
        if (frames.Count == 0)
        {
            return builder.Append(" @ (no managed frames)").ToString();
        }

        builder.Append(" @ ");
        for (int index = 0; index < frames.Count; index++)
        {
            if (index > 0)
            {
                builder.Append(" <- ");
            }

            builder.Append(frames[index]);
        }

        return builder.ToString();
    }

    /// <summary>The innermost exception of a wrapping chain.</summary>
    /// <param name="exception">The outermost exception.</param>
    /// <returns>The exception that actually names the defect.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is null.</exception>
    internal static Exception Unwrap(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        Exception root = exception;
        while (root.InnerException is Exception inner)
        {
            root = inner;
        }

        return root;
    }

    private static List<string> Frames(Exception exception)
    {
        var trace = new StackTrace(exception, fNeedFileInfo: false);
        var engine = new List<string>(FrameCount);
        string? outermost = null;

        foreach (StackFrame frame in trace.GetFrames())
        {
            if (frame.GetMethod() is not MethodBase method)
            {
                continue;
            }

            string name = Describe(method);
            outermost ??= name;

            if (name.StartsWith(EngineNamespacePrefix, StringComparison.Ordinal))
            {
                engine.Add(name);
                if (engine.Count == FrameCount)
                {
                    break;
                }
            }
        }

        if (engine.Count > 0)
        {
            return engine;
        }

        return outermost is null ? [] : [outermost + " (no engine frame)"];
    }

    private static string Describe(MethodBase method)
    {
        string type = method.DeclaringType?.FullName ?? "(global)";

        // Generic arity and closure/iterator mangling ("<Read>b__12_0") are kept: two lambdas in
        // one method are two different sites, and collapsing them would merge two bugs.
        return type + "." + method.Name;
    }
}
