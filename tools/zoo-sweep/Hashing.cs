using System.Security.Cryptography;

namespace Rendlio.Tools.ZooSweep;

/// <summary>
/// The one place the sweep turns bytes into an identity. Every committed number that has to name
/// a particular file names it by this hash: a dataset filename can embed a crawled URL or a
/// person's name, a hash cannot.
/// </summary>
internal static class Hashing
{
    /// <summary>Lowercase hex SHA-256 of a byte sequence.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>64 lowercase hex characters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bytes"/> is null.</exception>
    internal static string Hex(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }
}
