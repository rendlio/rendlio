using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Rendlio.Harness.Pipeline;

/// <summary>
/// Whether what makes the numbers here is main's. The tables in <c>data/benchmarks</c> are written from main alone, so
/// that no two changes ever meet in them.
/// </summary>
/// <param name="Number">
/// The number git gives main's content, which a table carries: it is the same in every repository that holds this
/// folder. Null when what is measured is not main's, or nobody can say.
/// </param>
/// <param name="Refusal">Why nothing that is measured here may be published, or null.</param>
/// <param name="Note">That there is no main to compare with, or null. It keeps nobody from publishing.</param>
internal sealed record MainState(string? Number, string? Refusal, string? Note)
{
    /// <summary>The state of a run that did not ask.</summary>
    internal static MainState Unasked { get; } = new(null, null, null);

    /// <summary>Asks <c>tools/real-workbooks/from-main.ps1</c>, as the scripts do that start the measuring.</summary>
    /// <param name="engine">The folder of the engine.</param>
    /// <returns>The answer; a refusal when there is none.</returns>
    internal static MainState Of(string engine)
    {
        ArgumentNullException.ThrowIfNull(engine);

        var start = new ProcessStartInfo(
            "pwsh",
            [
                "-NoProfile", "-NonInteractive", "-File",
                Path.Combine(HarnessRepoPaths.Root, "tools", "real-workbooks", "from-main.ps1"),
                "-Engine", engine,
            ])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        Process? started;
        try
        {
            started = Process.Start(start);
        }
        catch (Win32Exception exception)
        {
            return new(null, "PowerShell 7 (pwsh) has to say whether this is main's: " + exception.Message, null);
        }

        using Process process = started ?? throw new InvalidOperationException("Could not start pwsh.");
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string said = process.StandardOutput.ReadToEnd().ReplaceLineEndings("\n").Trim();
        string failed = errors.GetAwaiter().GetResult().ReplaceLineEndings("\n").Trim();
        process.WaitForExit();
        return process.ExitCode switch
        {
            0 => new(said, null, null),
            3 => new(null, null, said),
            _ => new(null, said.Length > 0 ? said : failed, null),
        };
    }
}
