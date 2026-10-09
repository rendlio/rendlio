using System.Globalization;
using System.Text;
using Rendlio.Ooxml;
using SharpFuzz;

namespace Rendlio.Fuzz;

/// <summary>
/// Entry point of the FS-12 §14 fuzz harness.
/// </summary>
/// <remarks>
/// <para>The command surface is the contract <c>.github/workflows/fuzz-nightly.yml</c> already
/// assumes, and is fixed by it:</para>
/// <list type="bullet">
/// <item><description><c>dotnet Rendlio.Fuzz.dll &lt;Target&gt;</c> — run the AFL fork server for
/// that target, taking each input on stdin.</description></item>
/// <item><description><c>dotnet Rendlio.Fuzz.dll &lt;Target&gt; &lt;file&gt;</c> — run one input
/// once, outside AFL, for reproduction.</description></item>
/// <item><description><c>dotnet Rendlio.Fuzz.dll --list</c> — the targets, for humans.</description></item>
/// </list>
/// <para><strong>The invariant this file exists to hold: no engine code runs outside
/// <see cref="Fuzzer.Run(Action{Stream})"/>.</strong> <c>sharpfuzz</c> rewrites the assemblies
/// under test so that every basic block writes a coverage byte through
/// <c>SharpFuzz.Common.Trace.SharedMem</c>, a raw pointer that is null until
/// <see cref="Fuzzer.Run(Action{Stream})"/> aims it at AFL's shared map — or, when AFL is absent,
/// at a buffer it allocates itself. Calling into <c>Rendlio.Ooxml</c> before that, even to read
/// <see cref="ResourceLimits.Defaults"/>, is a null dereference: measured, an instrumented build
/// died with a <see cref="NullReferenceException"/> inside
/// <c>ResourceLimits.FromProcessEnvironment</c> before a single byte of input was read. That is
/// why the reproduction path below also goes through <see cref="Fuzzer.Run(Action{Stream})"/>,
/// ignoring the stdin stream it is handed in favour of the file, and why the limits are resolved
/// inside the callback rather than beside the argument parsing where they would read better.
/// A build that is <em>not</em> instrumented — every local <c>dotnet run</c>, and the whole of
/// <c>tests/Rendlio.Fuzz.Tests</c> — is indifferent to all of this, which is exactly why the
/// mistake is easy to make and cheap to miss.</para>
/// <para>Exit codes are the harness's own, not FS-00 §8's: <c>0</c> when the input was handled
/// (completed, or refused exactly as the FS declares), <c>2</c> for a usage error. A finding does
/// not get a code — the exception escapes unhandled, which is both what AFL reads as
/// <c>FAULT_CRASH</c> and what puts the managed stack trace in the triage log.</para>
/// </remarks>
internal static class Program
{
    /// <summary>The input was handled: it completed, or a guard refused it as specified.</summary>
    private const int ExitOk = 0;

    /// <summary>The harness was invoked wrongly, or the environment misconfigures the limits.</summary>
    private const int ExitUsage = 2;

    private static int Main(string[] args)
    {
        try
        {
            // Every W-code message this prints carries an em dash or a §; without this a Windows
            // console transliterates them and a triage log stops matching the FS text.
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }
        catch (IOException)
        {
            // Redirected or closed stream — the bytes we write are still UTF-8.
        }

        return Run(args, Console.Out, Console.Error);
    }

    /// <summary>
    /// Runs one invocation. Exposed so the tests can drive the command surface in-process and see
    /// the exact output, the same arrangement <c>tools/gen-features</c> uses.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="stdout">Where results go.</param>
    /// <param name="stderr">Where usage errors go.</param>
    /// <returns>The process exit code.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        // Everything in this method is harness code, never instrumented. Resolving a target is a
        // dictionary-shaped lookup over string literals and delegates: it names engine types but
        // executes none of their bodies, so it is safe ahead of Fuzzer.Run. See the class remarks.
        if (args is ["--help" or "-h"])
        {
            WriteUsage(stdout);
            return ExitOk;
        }

        if (args is ["--list"])
        {
            WriteTargets(stdout);
            return ExitOk;
        }

        if (args.Length is 0 or > 2)
        {
            stderr.WriteLine("rendlio-fuzz: expected <Target> or <Target> <file>.");
            WriteUsage(stderr);
            return ExitUsage;
        }

        if (!FuzzTargets.TryGet(args[0], out FuzzTarget? target))
        {
            stderr.WriteLine("rendlio-fuzz: unknown target '" + args[0] + "'.");
            WriteTargets(stderr);
            return ExitUsage;
        }

        return args.Length == 2
            ? Replay(target, args[1], stdout, stderr)
            : Fuzz(target, stderr);
    }

    /// <summary>
    /// Hands the target to SharpFuzz. Under <c>afl-fuzz</c> this starts the fork server and loops
    /// until AFL stops it; run directly it executes the action once over stdin, which is what
    /// makes a piped input a usable smoke test on a machine with no AFL.
    /// </summary>
    /// <param name="target">The target to fuzz.</param>
    /// <param name="stderr">Where a misconfigured environment is reported.</param>
    /// <returns>The process exit code.</returns>
    private static int Fuzz(FuzzTarget target, TextWriter stderr)
    {
        ResourceLimits? limits = null;

        try
        {
            Fuzzer.Run(input =>
            {
                // Once per process (FS-12 §5 precedence, §16's read-at-start rule), so every
                // iteration measures the same registry and an input's verdict cannot depend on
                // when it was tried — but inside the callback, per the class remarks.
                limits ??= ResourceLimits.FromProcessEnvironment();
                target.Run(input, limits);
            });
        }
        catch (LimitOverrideException ex)
        {
            // Reachable when no AFL is driving us: SharpFuzz lets the callback's exception
            // propagate, so a mistyped RENDLIO_MAX_* still gets the one-line usage message. Under
            // afl-fuzz the same throw is reported as a crash on the first input, which is loud in
            // a different way and equally hard to miss.
            stderr.WriteLine("rendlio-fuzz: " + ex.Message);
            return ExitUsage;
        }

        return ExitOk;
    }

    /// <summary>Runs one committed input once and reports what the engine did with it.</summary>
    /// <param name="target">The target to replay against.</param>
    /// <param name="path">The input file — a seed, or a crash AFL minimised.</param>
    /// <param name="stdout">Where the outcome goes.</param>
    /// <param name="stderr">Where a missing file or a misconfigured environment is reported.</param>
    /// <returns>The process exit code.</returns>
    private static int Replay(FuzzTarget target, string path, TextWriter stdout, TextWriter stderr)
    {
        if (!File.Exists(path))
        {
            stderr.WriteLine("rendlio-fuzz: no such input file '" + path + "'.");
            return ExitUsage;
        }

        string? outcome = null;

        try
        {
            // Through Fuzzer.Run for the coverage pointer, not for the fuzzing: the stream it
            // supplies is stdin and is deliberately unused, because the input is the file. See
            // the class remarks — without this the triage step would report a
            // NullReferenceException in the harness instead of the crash it was asked to explain.
            Fuzzer.Run(_ =>
            {
                using FileStream input = File.OpenRead(path);
                outcome = target.Replay(input, ResourceLimits.FromProcessEnvironment());
            });
        }
        catch (LimitOverrideException ex)
        {
            stderr.WriteLine("rendlio-fuzz: " + ex.Message);
            return ExitUsage;
        }

        stdout.WriteLine(outcome);
        return ExitOk;
    }

    private static void WriteUsage(TextWriter writer)
    {
        writer.WriteLine("usage: dotnet Rendlio.Fuzz.dll <Target>          fuzz <Target>; afl-fuzz supplies input on stdin");
        writer.WriteLine("       dotnet Rendlio.Fuzz.dll <Target> <file>   replay one input once, outside AFL");
        writer.WriteLine("       dotnet Rendlio.Fuzz.dll --list            list the targets");
        writer.WriteLine();
        writer.WriteLine("Seeds live in spec/fuzz-seeds/<Target>/; minimised crashes in spec/fuzz-corpus/.");
        writer.WriteLine("Contract and local instructions: tests/Rendlio.Fuzz/README.md (FS-12 §14).");
    }

    private static void WriteTargets(TextWriter writer)
    {
        writer.WriteLine("targets:");
        foreach (FuzzTarget target in FuzzTargets.All)
        {
            writer.WriteLine(string.Format(
                CultureInfo.InvariantCulture,
                // Width 18 is `NumberFormatParser`, the longest target name. The padding is
                // cosmetic — fuzz-nightly.yml's live probe reads field 1, not a column — but a
                // ragged list is the sort of thing someone straightens by reordering the holes,
                // which FuzzCommandLineTests pins against.
                "  {0,-18} {1,-20} {2}",
                target.Name,
                target.SpecName,
                target.Summary));
        }
    }
}
