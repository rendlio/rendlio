using System.Diagnostics;

namespace Rendlio.Engine.Tests;

/// <summary>What a test needs from the system and .NET does not offer: links, drives, volume names.</summary>
internal static class Shell
{
    /// <summary>Gives a file a second name, as <c>ln</c> does.</summary>
    /// <param name="existing">The file.</param>
    /// <param name="second">Its second name.</param>
    internal static void HardLink(string existing, string second)
    {
        if (OperatingSystem.IsWindows())
        {
            Command("mklink", "/H", second, existing);
        }
        else
        {
            Run("ln", existing, second);
        }
    }

    /// <summary>Gives a folder a second name: a junction on Windows, which needs no right, a link elsewhere.</summary>
    /// <param name="link">The second name.</param>
    /// <param name="folder">The folder.</param>
    internal static void FolderLink(string link, string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            Command("mklink", "/J", link, folder);
        }
        else
        {
            Directory.CreateSymbolicLink(link, folder);
        }
    }

    /// <summary>Takes the second name away again, and leaves the folder.</summary>
    /// <param name="link">The second name.</param>
    internal static void RemoveFolderLink(string link)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.Delete(link);
        }
        else
        {
            File.Delete(link);
        }
    }

    /// <summary>Runs a command of the Windows shell, without a window, and requires it to succeed.</summary>
    /// <param name="arguments">The command and its arguments.</param>
    /// <returns>What it printed.</returns>
    internal static string Command(params string[] arguments) => Run("cmd.exe", ["/c", .. arguments]);

    private static string Run(string program, params string[] arguments)
    {
        using Process process = Process.Start(new ProcessStartInfo(program, arguments)
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        process.ExitCode.ShouldBe(0, output);
        return output;
    }
}
