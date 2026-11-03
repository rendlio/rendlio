using System.Diagnostics;

namespace Rendlio.Render.Pdf;

/// <summary>
/// The bit sink RFC 1951 §3.1 describes: bits fill each byte from the least significant end, and a
/// byte is emitted once it is full.
/// </summary>
/// <remarks>
/// The one asymmetry in the format lives here rather than at the call sites. Huffman codes are
/// packed "starting with the most significant bit of the code", while everything else — block
/// headers, HLIT/HDIST/HCLEN, length and distance extra bits — is packed starting with the least
/// significant bit. This writer only knows the least-significant-first rule;
/// <see cref="HuffmanCode"/> hands it codes whose bits are already reversed, which is what makes
/// the two rules one operation.
/// </remarks>
internal sealed class DeflateBitWriter
{
    private byte[] _buffer;
    private int _length;
    private uint _bits;
    private int _bitCount;

    internal DeflateBitWriter(int capacity)
    {
        _buffer = new byte[Math.Max(capacity, 16)];
    }

    /// <summary>
    /// How many bits have been written, whole bytes included. The block chooser needs it to price
    /// a stored block, whose padding to the next byte boundary depends on where the block starts.
    /// </summary>
    internal long BitPosition => ((long)_length * 8) + _bitCount;

    /// <summary>Writes the low <paramref name="count"/> bits of <paramref name="value"/>, least significant first.</summary>
    /// <param name="value">The value whose low bits are written.</param>
    /// <param name="count">How many bits to take, 0 to 24.</param>
    internal void WriteBits(int value, int count)
    {
        _bits |= (uint)(value & ((1 << count) - 1)) << _bitCount;
        _bitCount += count;

        while (_bitCount >= 8)
        {
            Append((byte)_bits);
            _bits >>= 8;
            _bitCount -= 8;
        }
    }

    /// <summary>Pads with zero bits to the next byte boundary. A no-op when already aligned.</summary>
    internal void AlignToByte()
    {
        if (_bitCount > 0)
        {
            Append((byte)_bits);
            _bits = 0;
            _bitCount = 0;
        }
    }

    /// <summary>Writes one whole byte. The writer must be byte-aligned.</summary>
    /// <param name="value">The byte to write.</param>
    /// <remarks>
    /// The precondition is asserted rather than left to the reader because breaking it is silent:
    /// the byte would land in the buffer ahead of the bits still pending in <c>_bits</c>, and those
    /// bits would then be emitted after it. The result is a well-formed-looking stream in the wrong
    /// order — and since the byte pins in <c>Fs07FlateDeterminismTests</c> are self-generated change
    /// detectors, the first reflex on the red they produce would be to refresh the table.
    /// <see cref="AlignToByte"/> is what establishes the precondition.
    /// </remarks>
    internal void WriteByte(byte value)
    {
        Debug.Assert(_bitCount == 0, "WriteByte on an unaligned writer; call AlignToByte first.");
        Append(value);
    }

    /// <summary>Writes a run of whole bytes. The writer must be byte-aligned.</summary>
    /// <param name="values">The bytes to write.</param>
    /// <remarks>Asserted for the same reason as <see cref="WriteByte"/>, and it is the same bug.</remarks>
    internal void WriteBytes(ReadOnlySpan<byte> values)
    {
        Debug.Assert(_bitCount == 0, "WriteBytes on an unaligned writer; call AlignToByte first.");
        Grow(values.Length);
        values.CopyTo(_buffer.AsSpan(_length));
        _length += values.Length;
    }

    /// <summary>The bytes written so far, byte-aligned.</summary>
    /// <returns>A fresh array of exactly the written length.</returns>
    internal byte[] ToArray() => _buffer.AsSpan(0, _length).ToArray();

    private void Append(byte value)
    {
        Grow(1);
        _buffer[_length] = value;
        _length++;
    }

    private void Grow(int extra)
    {
        if (_length + extra <= _buffer.Length)
        {
            return;
        }

        int capacity = _buffer.Length;
        while (capacity < _length + extra)
        {
            capacity *= 2;
        }

        Array.Resize(ref _buffer, capacity);
    }
}
