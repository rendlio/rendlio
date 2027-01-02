using System.Runtime.InteropServices;

namespace Rendlio;

/// <summary>The hash of a table's key that is, or holds, numbers of the file (FS-12 §2, T19).</summary>
/// <remarks>
/// <para><b>Who writes the file chooses these numbers.</b> .NET's hash of a <see langword="double"/> is its two halves
/// exclusive-or, that of a whole number is the number, and that of a record is a fixed sum over its members. So numbers
/// that all have one hash take a line of a script to write down, and a table that has them for keys is a list, gone
/// through for every new one: 200,000 numbers under a rule for duplicates took three minutes instead of eight
/// seconds.</para>
/// <para><b>Not <see cref="HashCode"/></b>, though it starts from a number of its own in every process: two steps, one in
/// each half of a <see langword="double"/>, take back what the other does whatever it starts from, and most of 100,000
/// numbers on that line have one hash again. .NET's hash of a text is made so that nobody can aim at it, and a number is
/// a text of two or four signs here.</para>
/// <para><b>The hash differs from run to run and nothing else does</b> (FS-00 §3 R4): no table is gone through in the
/// order of its hashes.</para>
/// <para>Compiled into each assembly that has such a table: two of them have no other use for the model.</para>
/// </remarks>
internal static class KeyHash
{
    /// <summary>The hash of several whole numbers in their order.</summary>
    /// <param name="parts">The numbers.</param>
    /// <returns>The hash.</returns>
    internal static int Of(params ReadOnlySpan<int> parts) => string.GetHashCode(MemoryMarshal.Cast<int, char>(parts));

    /// <summary>The hash of a whole number of 64 bits, every bit of it: as a <see langword="double"/>, hundreds of them around 2^62 are one.</summary>
    /// <param name="number">The number.</param>
    /// <returns>The hash.</returns>
    internal static int Of(long number) => Of((int)number, (int)(number >> 32));

    /// <summary>The hash of a number, one for 0 and -0, which are equal.</summary>
    /// <param name="number">The number.</param>
    /// <returns>The hash.</returns>
    internal static int Of(double number) =>
        Of(BitConverter.DoubleToInt64Bits(double.IsNaN(number) ? double.NaN : number + 0.0));
}

/// <summary>A number of the file as the key of a table, or as a part of one: equal as it is, but with <see cref="KeyHash"/>'s hash.</summary>
/// <param name="number">The number. A whole one is the same key as the <see langword="double"/> it equals.</param>
internal readonly struct NumberKey(double number) : IEquatable<NumberKey>
{
    /// <summary>The number.</summary>
    internal double Number { get; } = number;

    /// <summary>A number where a key is asked for.</summary>
    /// <param name="number">The number.</param>
    public static implicit operator NumberKey(double number) => new(number);

    /// <inheritdoc/>
    public bool Equals(NumberKey other) => Number.Equals(other.Number);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is NumberKey other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => KeyHash.Of(Number);
}
