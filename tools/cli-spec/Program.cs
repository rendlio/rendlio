using System.Text;
using System.Text.Json;
using Rendlio.Cli;

namespace Rendlio.Tools.CliSpecEmitter;

/// <summary>
/// Entry point for the CLI-spec emitter. Contract: <c>tools/cli-spec/README.md</c>.
/// </summary>
/// <remarks>
/// <para><strong>What it is.</strong> A file writer around <see cref="CliSpec"/>, which is where the
/// FS-10 §8 spec is rendered from the grammar. <c>write</c> puts this build's rendering at a path;
/// <c>check</c> compares a file with the rendering for the file's own <c>version</c>, so a
/// committed snapshot is held against the surface and not against the build number. The build of
/// this project runs <c>write</c> beside Rendlio.Cli's binary (see the project file).</para>
/// <para><strong>What it is not.</strong> A verb of <c>rendlio</c>: FS-10 §1's grammar is closed,
/// which is why the spec is the build's artifact rather than the executable's output. Nor a second
/// renderer — every byte it writes is <see cref="CliSpec"/>'s, and it reads no clock, no
/// environment and nothing but the file it is pointed at.</para>
/// </remarks>
internal static class Program
{
    /// <summary>The file was written, was already current, or matches.</summary>
    internal const int ExitSuccess = 0;

    /// <summary>The file differs from what this build generates — see stderr.</summary>
    internal const int ExitDrift = 1;

    /// <summary>The file could not be read, or is not a spec with a version.</summary>
    internal const int ExitUnreadable = 2;

    /// <summary>The command line is wrong.</summary>
    internal const int ExitUsage = 3;

    /// <summary>Anything unforeseen; the stack trace goes to stderr.</summary>
    internal const int ExitInternalError = 4;

    private static int Main(string[] args)
    {
        try
        {
            // The FS-10 §9 quote carries no non-ASCII, but the console still gets UTF-8 so a path a
            // user typed comes back as they typed it.
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }
        catch (IOException)
        {
            // Redirected or closed stream — the bytes we write are still UTF-8.
        }

        return Run(args, Console.Out, Console.Error);
    }

    /// <summary>
    /// Runs one invocation. Exposed so the tests can drive it in-process and see the exact bytes,
    /// the same arrangement <c>tools/gen-features</c> and <c>tools/test-gate</c> use.
    /// </summary>
    /// <param name="args">The command line.</param>
    /// <param name="stdout">Where the one-line outcome goes.</param>
    /// <param name="stderr">Where a drift report or a usage error goes.</param>
    /// <returns>The process exit code.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        try
        {
            return Dispatch(args, stdout, stderr);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            stderr.WriteLine(ex.ToString());
            return ExitInternalError;
        }
    }

    private static int Dispatch(string[] args, TextWriter stdout, TextWriter stderr)
    {
        switch (args)
        {
            case ["write", string target]:
                return Write(target, stdout);
            case ["check", string target]:
                return Check(target, stdout, stderr);
            case ["--help"] or ["-h"]:
                WriteUsage(stdout);
                return ExitSuccess;
            default:
                WriteUsage(stderr);
                return ExitUsage;
        }
    }

    /// <summary>
    /// Writes this build's spec at <paramref name="path"/>, unless the file already holds those
    /// bytes — a build that changed nothing leaves the artifact's timestamp alone.
    /// </summary>
    private static int Write(string path, TextWriter stdout)
    {
        byte[] bytes = CliSpec.Utf8Bytes();

        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
        {
            stdout.WriteLine($"cli-spec: {path} up to date");
            return ExitSuccess;
        }

        string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllBytes(path, bytes);
        stdout.WriteLine($"cli-spec: wrote {path}");
        return ExitSuccess;
    }

    /// <summary>
    /// Compares the file at <paramref name="path"/> with the spec this build renders for the
    /// file's own <c>version</c>: the surface is what is held, the number is the file's.
    /// </summary>
    private static int Check(string path, TextWriter stdout, TextWriter stderr)
    {
        if (!File.Exists(path))
        {
            stderr.WriteLine($"cli-spec: {path} not found");
            return ExitUnreadable;
        }

        byte[] committed = File.ReadAllBytes(path);
        string? version = SpecDiff.VersionOf(committed);
        if (version is null)
        {
            stderr.WriteLine($"cli-spec: {path} is not a JSON object carrying a string 'version'");
            return ExitUnreadable;
        }

        byte[] generated = CliSpec.Utf8Bytes(version);
        if (committed.AsSpan().SequenceEqual(generated))
        {
            stdout.WriteLine($"cli-spec: {path} matches what this build generates (version {version})");
            return ExitSuccess;
        }

        stderr.WriteLine($"cli-spec: {path} differs from what this build generates.");
        stderr.WriteLine(SpecDiff.Describe(committed, generated));
        stderr.WriteLine($"FS-10 section 9: {CliSpec.StabilityPromise}");
        stderr.WriteLine(
            "A difference is a CLI surface change: amend FS-10 section 2 first, then regenerate deliberately "
            + $"with 'cli-spec write {path}' and review the diff against that promise.");
        return ExitDrift;
    }

    private static void WriteUsage(TextWriter writer)
    {
        writer.WriteLine("usage:");
        writer.WriteLine("  cli-spec write <path>   write this build's cli-spec.json at <path> (only when the bytes differ)");
        writer.WriteLine("  cli-spec check <path>   compare <path> with what this build generates for the file's own version");
        writer.WriteLine("exit codes: 0 written, current or matching; 1 differs; 2 unreadable; 3 usage; 4 internal error");
    }
}

/// <summary>
/// Reads the one field of a spec that <c>check</c> takes from the file, and describes a difference
/// in a line a reader can act on.
/// </summary>
internal static class SpecDiff
{
    /// <summary>The <c>version</c> of a spec document, or <see langword="null"/> when it has none.</summary>
    /// <param name="spec">The document's bytes.</param>
    /// <returns>The version string, or null for anything that is not a spec.</returns>
    internal static string? VersionOf(byte[] spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        // A byte-order mark is drift, not unreadability. The emitter writes none, and `check` has to
        // read the version past one so that its verdict can name the byte (Describe does) instead
        // of declaring a spec that differs by three bytes to be no spec at all.
        ReadOnlyMemory<byte> body = StartsWithBom(spec) ? spec.AsMemory(Utf8Bom.Length) : spec;

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("version", out JsonElement version)
                && version.ValueKind == JsonValueKind.String
                ? version.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// What separates two renderings, in a line a reader can act on: a byte-order mark or CRLF
    /// line endings the file has and the emitter never writes; otherwise the first line on which the
    /// two differ, quoted from both sides, or the length difference when one is a prefix of the
    /// other.
    /// </summary>
    /// <param name="expected">The bytes the file holds.</param>
    /// <param name="actual">The bytes this build generates.</param>
    /// <returns>One or two lines of ASCII, without a trailing newline.</returns>
    internal static string Describe(byte[] expected, byte[] actual)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);

        // The two byte-level ways a file stops being the emitter's while reading identically line
        // by line are named first, because a line comparison would report each as a first line that
        // differs from one that prints the same.
        if (StartsWithBom(expected) && !StartsWithBom(actual))
        {
            return "the file starts with a UTF-8 byte-order mark; the generated spec carries none";
        }

        if (Array.IndexOf(expected, (byte)'\r') >= 0 && Array.IndexOf(actual, (byte)'\r') < 0)
        {
            return "the file has CRLF line endings; the generated spec is LF on every host";
        }

        string[] left = Encoding.UTF8.GetString(expected).Split('\n');
        string[] right = Encoding.UTF8.GetString(actual).Split('\n');

        for (int index = 0; index < Math.Min(left.Length, right.Length); index++)
        {
            if (!string.Equals(left[index], right[index], StringComparison.Ordinal))
            {
                return $"first difference at line {index + 1}:\n  file:      {left[index]}\n  generated: {right[index]}";
            }
        }

        return left.Length == right.Length
            ? "the two differ only in bytes a line comparison does not show"
            : $"the file has {left.Length} lines where the generated spec has {right.Length}; the shorter is a prefix of the longer";
    }

    /// <summary>Whether the bytes open with the UTF-8 byte-order mark the emitter never writes.</summary>
    /// <param name="bytes">A file's bytes.</param>
    /// <returns>Whether the first three bytes are <c>EF BB BF</c>.</returns>
    internal static bool StartsWithBom(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return bytes.AsSpan().StartsWith(Utf8Bom);
    }

    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];
}
