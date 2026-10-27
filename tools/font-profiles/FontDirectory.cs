using System.Globalization;
using System.Security.Cryptography;

namespace Rendlio.Tools.FontProfiles;

/// <summary>
/// One font file as it is on disk: where it is, what it hashes to, and what families it declares.
/// </summary>
/// <param name="Path">Absolute path.</param>
/// <param name="FileName">The leaf name, as a lock row spells it.</param>
/// <param name="Sha256">Lower-case hex SHA-256 of the bytes.</param>
/// <param name="SizeBytes">The length.</param>
/// <param name="Families">Every family the file declares, primary first, or empty when unreadable.</param>
/// <param name="Error">Why the families could not be read, or null.</param>
internal sealed record FontFile(
    string Path,
    string FileName,
    string Sha256,
    long SizeBytes,
    IReadOnlyList<string> Families,
    string? Error);

/// <summary>
/// Lists and hashes the font files in a directory — the filesystem half of everything else here,
/// kept separate so the verifier, the recorder and the binder are pure functions over facts.
/// </summary>
/// <remarks>
/// <para><strong>Listing, never <c>File.Exists</c>.</strong> The same rule
/// <c>tools/licence-gate</c>'s scanner states and for the same reason: <c>File.Exists</c> answers
/// yes to a differently-cased name on Windows and no on the Linux runner, so a profile whose lock
/// says <c>Arial.ttf</c> and whose directory holds <c>arial.ttf</c> would verify here and fail on
/// CI. Names are compared ORDINALLY against the listing, which gives one verdict on both
/// (<c>docs/DEVELOPMENT.md</c> §6 row 2).</para>
/// <para><strong>Non-recursive.</strong> FS-06 §1 step 1 scans <c>--fonts-dir</c> non-recursively,
/// so a face in a subdirectory is a face the engine will never resolve. Listing it would put a font
/// in the lock that the profile does not actually offer.</para>
/// </remarks>
internal static class FontDirectory
{
    /// <summary>Every font file directly inside <paramref name="directory"/>, ordinal by name.</summary>
    /// <param name="directory">Absolute directory path.</param>
    /// <returns>The files, hashed and named; empty when the directory does not exist.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="directory"/> is null.</exception>
    /// <exception cref="IOException">A file could not be read.</exception>
    internal static IReadOnlyList<FontFile> List(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);

        if (!Directory.Exists(directory))
        {
            return [];
        }

        var files = new List<FontFile>();
        foreach (string path in Directory.EnumerateFiles(directory))
        {
            string name = Path.GetFileName(path);
            if (FontProfile.IsFontFile(name))
            {
                files.Add(Read(path));
            }
        }

        files.Sort(static (left, right) => string.CompareOrdinal(left.FileName, right.FileName));
        return files;
    }

    /// <summary>Reads one font file: its hash, its size and the families it declares.</summary>
    /// <param name="path">Absolute path.</param>
    /// <returns>The file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="IOException">The file could not be read.</exception>
    internal static FontFile Read(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        byte[] bytes = File.ReadAllBytes(path);
        OpenTypeNames.Result names = OpenTypeNames.Read(bytes);
        return new FontFile(
            path,
            Path.GetFileName(path),
            Hash(bytes),
            bytes.LongLength,
            names.Families,
            names.Error);
    }

    /// <summary>Lower-case hex SHA-256 of <paramref name="bytes"/>.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>64 lower-case hex characters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bytes"/> is null.</exception>
    internal static string Hash(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    /// <summary>A count with its noun, for a one-line verdict.</summary>
    /// <param name="count">How many.</param>
    /// <param name="singular">The singular noun.</param>
    /// <returns>e.g. <c>1 font</c> / <c>32 fonts</c>.</returns>
    internal static string Count(int count, string singular) =>
        count == 1
            ? "1 " + singular
            : count.ToString(CultureInfo.InvariantCulture) + " " + singular + "s";
}
