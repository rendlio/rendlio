using System.ComponentModel;
using System.Diagnostics;

namespace Rendlio.Tools.FontProfiles.Tests;

/// <summary>
/// <c>fetch.ps1</c>'s exit ladder, taken from a real process because that is the only place it is
/// observable.
/// </summary>
/// <remarks>
/// <para>The one thing in this suite that starts a process, and the reason is specific. Under
/// <c>$ErrorActionPreference = 'Stop'</c> a <c>Write-Error</c> is a <em>terminating</em> error, so
/// an <c>exit 2</c> written on the next line never runs and pwsh returns <c>1</c> — the code this
/// repository reserves for a gate failure, which is a statement about the corpus and precisely what
/// a failed provisioning step is not. None of that is visible in the script's text: the literal
/// <c>2</c> is right there in the source either way, and only the process's exit code tells you
/// whether it was reached. Both rows below returned <c>1</c> before the body became one
/// try/catch.</para>
/// <para>No network is reached. Each case fails before the first download — one on the repo-root
/// walk, one on the lock's <c>state</c> — which is also why these two are the rungs worth pinning:
/// they are the two an operator actually hits.</para>
/// </remarks>
public sealed class FetchScriptTests
{
    private const string ScriptPath = "tools/font-profiles/fetch.ps1";

    private static string Repo =>
        RepoLocator.Locate(AppContext.BaseDirectory)
        ?? throw new InvalidOperationException("the suite must run from inside a checkout");

    /// <summary>
    /// The rung the script's own <c>.NOTES</c> and README document, and the one that was
    /// unreachable: a profile whose lock is not <c>locked</c> has nothing to fetch against.
    /// </summary>
    [Fact]
    public async Task An_unregistered_profile_is_refused_with_two()
    {
        using var tree = TestProfile.Create(FontProfile.OflOnly);
        tree.WriteLock(new FontLock(
            FontLock.SupportedSchemaVersion,
            FontProfile.OflOnly,
            FontProfileState.Unregistered,
            ["Carlito"],
            []));
        File.WriteAllText(
            Path.Combine(tree.Spec(FontProfile.OflOnly), FontProfile.SourcesFileName),
            """{ "schemaVersion": 1, "profile": "ofl-only", "archives": [], "files": [] }""");

        (int code, string stderr) = await RunAsync(PlaceScript(tree.Root));

        code.ShouldBe(Program.ExitInfrastructure, stderr);
        stderr.ShouldContain("unregistered");
    }

    /// <summary>
    /// A <c>throw</c> from the body, taken through the same catch. It also pins the shape of what
    /// reaches stderr: one sentence, rather than the multi-line PowerShell exception dump — which
    /// carries the script's absolute path, and so the machine's user name — that an uncaught
    /// terminating error prints.
    /// </summary>
    [Fact]
    public async Task A_copy_outside_a_checkout_is_refused_with_two_and_one_line()
    {
        string outside = Path.Combine(Path.GetTempPath(), "rendlio-fp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            (int code, string stderr) = await RunAsync(PlaceScript(outside, nested: false));

            code.ShouldBe(Program.ExitInfrastructure, stderr);
            stderr.ShouldContain("could not locate the repo root");
            stderr.Trim().ShouldNotContain("\n", Case.Sensitive, stderr);
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    /// <summary>
    /// Copies the committed script into a throwaway tree. Copied rather than run in place because
    /// the repo-root walk starts at the script's own directory, so where the file sits IS the
    /// input under test.
    /// </summary>
    private static string PlaceScript(string root, bool nested = true)
    {
        string directory = nested ? Path.Combine(root, "tools", "font-profiles") : root;
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "fetch.ps1");
        File.Copy(RepoLocator.Absolute(Repo, ScriptPath), path);
        return path;
    }

    private static async Task<(int Code, string Stderr)> RunAsync(string script)
    {
        var info = new ProcessStartInfo("pwsh")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        info.ArgumentList.Add("-NoProfile");
        info.ArgumentList.Add("-File");
        info.ArgumentList.Add(script);

        using Process process = Start(info);

        // Both streams are drained before the wait: a child that fills a redirected pipe blocks on
        // the write, and a parent that waited first would then wait for a process that cannot exit.
        Task<string> error = process.StandardError.ReadToEndAsync();
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        await output;
        return (process.ExitCode, await error);
    }

    private static Process Start(ProcessStartInfo info)
    {
        try
        {
            return Process.Start(info)!;
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException(
                "pwsh 7 is not on PATH. fetch.ps1 is `#requires -Version 7`, and every lane that "
                + "runs this suite has it: the Windows box, mcr.microsoft.com/dotnet/sdk:10.0 at "
                + "/usr/bin/pwsh, and ubuntu-latest.",
                ex);
        }
    }
}
