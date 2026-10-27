namespace Rendlio.Tools.FontProfiles.Tests;

/// <summary>
/// A throwaway tree holding a repo marker, a committed profile directory and a materialised one —
/// enough for <see cref="Program.Run"/> to be driven end to end without touching the real repo.
/// </summary>
/// <remarks>
/// Under the test host's own temp directory and deleted on dispose. Every path is built from
/// <see cref="Path.Combine(string, string)"/> rather than spelled with a separator, because the
/// suite runs on Windows locally and Linux in CI (<c>docs/DEVELOPMENT.md</c> §6 row 2).
/// </remarks>
internal sealed class TestProfile : IDisposable
{
    private TestProfile(string root)
    {
        Root = root;
    }

    /// <summary>The synthetic repo root — holds <c>rendlio.sln</c> so the locator stops here.</summary>
    internal string Root { get; }

    /// <summary>Creates the tree for one profile.</summary>
    /// <param name="profile">The profile name.</param>
    /// <returns>The tree.</returns>
    internal static TestProfile Create(string profile)
    {
        string root = Path.Combine(Path.GetTempPath(), "rendlio-fp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, RepoLocator.Marker), string.Empty);
        Directory.CreateDirectory(SpecDirectory(root, profile));
        Directory.CreateDirectory(ProfileDirectory(root, profile));
        return new TestProfile(root);
    }

    /// <summary>Absolute path of a profile's committed directory in this tree.</summary>
    /// <param name="profile">The profile name.</param>
    /// <returns>The directory.</returns>
    internal string Spec(string profile) => SpecDirectory(Root, profile);

    /// <summary>Absolute path of a profile's materialised directory in this tree.</summary>
    /// <param name="profile">The profile name.</param>
    /// <returns>The directory.</returns>
    internal string Materialised(string profile) => ProfileDirectory(Root, profile);

    /// <summary>Writes a profile's lock, canonically.</summary>
    /// <param name="fontLock">The lock.</param>
    internal void WriteLock(FontLock fontLock) =>
        FontLockWriter.Write(Path.Combine(Spec(fontLock.Profile), FontProfile.LockFileName), fontLock);

    /// <summary>Writes a profile's lock verbatim, for the shapes the writer would never produce.</summary>
    /// <param name="profile">The profile name.</param>
    /// <param name="json">The exact text.</param>
    internal void WriteLockText(string profile, string json) =>
        File.WriteAllText(Path.Combine(Spec(profile), FontProfile.LockFileName), json);

    /// <summary>Puts a font file into the materialised directory and returns what it hashed to.</summary>
    /// <param name="profile">The profile name.</param>
    /// <param name="fileName">The file's leaf name.</param>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The file as <see cref="FontDirectory"/> reads it.</returns>
    internal FontFile Place(string profile, string fileName, byte[] bytes)
    {
        string path = Path.Combine(Materialised(profile), fileName);
        File.WriteAllBytes(path, bytes);
        return FontDirectory.Read(path);
    }

    /// <summary>Runs the tool in this tree.</summary>
    /// <param name="stdout">Receives standard output.</param>
    /// <param name="stderr">Receives standard error.</param>
    /// <param name="args">The command line, without <c>--repo-root</c>.</param>
    /// <returns>The exit code.</returns>
    internal int Run(out string stdout, out string stderr, params string[] args)
    {
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();
        int code = Program.Run([.. args, "--repo-root", Root], outWriter, errWriter, Root);
        stdout = outWriter.ToString();
        stderr = errWriter.ToString();
        return code;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover temp tree is not worth failing a suite over, and on Windows a virus
            // scanner can still hold a handle on a file the test wrote a millisecond ago.
        }
    }

    private static string SpecDirectory(string root, string profile) =>
        Path.Combine(root, "spec", "font-profiles", profile);

    private static string ProfileDirectory(string root, string profile) =>
        Path.Combine(root, FontProfile.DefaultRoot, profile);
}
