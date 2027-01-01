using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Rendlio.Recalc;

/// <summary>
/// The little-endian columnar wire format of FS-11 §5.2 — ADR-019 decision 5, and the managed
/// mirror of <c>native/rendlio-recalc-shim/src/wire.rs</c>.
/// </summary>
/// <remarks>
/// <para><b>Two hand-written codecs, one format, and that is a decision rather than an
/// oversight.</b> ADR-019 decision 5 measured the columnar buffer against UTF-8 JSON on this
/// scope's own payload and refused to add FlatBuffers — "a dependency and a schema compiler to
/// answer a question a 200-line hand-rolled codec already answers" — so there is no generator to
/// emit both halves. What keeps them one format is that every constant below carries the Rust
/// constant's own value with that constant named beside it, and that the native test lane drives
/// the real library: a field added on one side and not the other is a truncated read, which
/// <see cref="WireReader"/> raises as a fault.</para>
/// <para><b>Numbers cross as IEEE bits.</b> Never as text: a <c>double</c> written and re-parsed
/// through a decimal form is not the same 64 bits, and what consumes a formatting-scope result is
/// a comparison (FS-04 §5.1's <c>cmp</c>, a cfvo threshold) where a last-bit change is a cell that
/// takes a different colour. FS-11 <b>OPEN-9</b>'s documented fallback is bit-identical.</para>
/// </remarks>
internal static class ShimWire
{
    /// <summary><c>MAGIC_OPTIONS</c> — <c>rendlio_recalc_v1_create</c>'s blob ("RRO1").</summary>
    internal const uint MagicOptions = 0x3152_524F;

    /// <summary><c>MAGIC_WORKBOOK</c> — the values-only snapshot ("RRW2").</summary>
    internal const uint MagicWorkbook = 0x3257_5252;

    /// <summary>
    /// <c>MAGIC_FORMATTING</c> — the one request both §4 members send ("RRF1"). The cell list, not
    /// the magic, selects the analysis form from the evaluating one (FS-11 §5.2, OPEN-15).
    /// </summary>
    internal const uint MagicFormatting = 0x3146_5252;

    /// <summary><c>MAGIC_PREPARED</c> — the analysis form's response ("RRD2").</summary>
    internal const uint MagicPrepared = 0x3244_5252;

    /// <summary><c>MAGIC_VALUES</c> — the evaluating form's value plane ("RRV1").</summary>
    internal const uint MagicValues = 0x3156_5252;

    /// <summary><c>MAGIC_ENGINE_INFO</c> — <c>rendlio_recalc_v1_engine_info</c>'s response ("RRI1").</summary>
    internal const uint MagicEngineInfo = 0x3149_5252;

    /// <summary><c>"RRC1"</c>: a workbook with its formulas.</summary>
    internal const uint MagicFormulas = 0x3143_5252;

    /// <summary><c>"RRG1"</c>: what the formulas are made of.</summary>
    internal const uint MagicFacts = 0x3147_5252;

    /// <summary><c>"RRR1"</c>: calculated cells.</summary>
    internal const uint MagicResults = 0x3152_5252;

    /// <summary><c>"RRT1"</c>: the texts <c>TEXT</c> gives.</summary>
    internal const uint MagicTexts = 0x3154_5252;

    /// <summary>A text is asked of a number.</summary>
    internal const byte TextOfNumber = 0;

    /// <summary>The text follows.</summary>
    internal const byte TextWritten = 0;

    /// <summary>It is <c>#VALUE!</c>.</summary>
    internal const byte TextIsError = 1;

    /// <summary>Excel's text is not known.</summary>
    internal const byte TextUnknown = 2;

    /// <summary>A formula in one cell.</summary>
    internal const byte FormulaOrdinary = 0;

    /// <summary>An array formula, with the rows and columns it fills.</summary>
    internal const byte FormulaArray = 1;

    /// <summary>An array formula that fills as many cells as its result has.</summary>
    internal const byte FormulaDynamic = 2;

    /// <summary>An earlier formula of the list, moved.</summary>
    internal const byte FormulaShared = 3;

    /// <summary><c>EXPR_TEXT</c> — the expression field is length-prefixed UTF-8 formula text.</summary>
    internal const byte ExpressionText = 0;

    /// <summary><c>EXPR_PREPARED</c> — the expression field is a token an analysis returned.</summary>
    internal const byte ExpressionPrepared = 1;

    /// <summary><c>KIND_NUMBER</c>.</summary>
    internal const byte KindNumber = 0;

    /// <summary><c>KIND_TEXT</c>.</summary>
    internal const byte KindText = 1;

    /// <summary><c>KIND_BOOL_TRUE</c>.</summary>
    internal const byte KindBooleanTrue = 2;

    /// <summary><c>KIND_BOOL_FALSE</c>.</summary>
    internal const byte KindBooleanFalse = 3;

    /// <summary><c>KIND_EMPTY</c> — an absent cell on the way in, no value on the way out.</summary>
    internal const byte KindEmpty = 4;

    /// <summary><c>KIND_ERROR</c>; the number plane carries the code, the pool the literal.</summary>
    internal const byte KindError = 5;

    /// <summary>
    /// <c>ERR_OTHER</c> — an engine error kind FS-01 §4.3 does not name, and deliberately not an
    /// ordinal of anything: at 255 it can never be mistaken for a
    /// <see cref="Rendlio.Model.CellError"/> member.
    /// </summary>
    internal const double ErrorKindOther = 255.0;

    /// <summary><c>DATE_SYSTEM_1900</c> (FS-01 §4.4).</summary>
    internal const byte DateSystem1900 = 0;

    /// <summary><c>DATE_SYSTEM_1904</c> (FS-01 §4.4).</summary>
    internal const byte DateSystem1904 = 1;

    /// <summary><c>SCOPE_WORKBOOK</c>; any other value is a zero-based sheet index.</summary>
    internal const uint ScopeWorkbook = uint.MaxValue;

    /// <summary><c>FLAG_EXTERNAL_REFERENCE</c> — §2.7 (c) row 3.</summary>
    internal const uint FlagExternalReference = 1 << 0;

    /// <summary><c>FLAG_ARRAY_LITERAL</c> — §2.7 (c) row 4.</summary>
    internal const uint FlagArrayLiteral = 1 << 1;

    /// <summary><c>FLAG_STRUCTURED_REFERENCE</c> — §2.7 (c) row 5.</summary>
    internal const uint FlagStructuredReference = 1 << 2;

    /// <summary><c>FLAG_UNRESOLVED_NAME</c> — §2.7 (c) row 6.</summary>
    internal const uint FlagUnresolvedName = 1 << 3;

    /// <summary><c>FLAG_UNSUPPORTED</c> — §2.7 (c) row 1's forms, as far as the shim sees them.</summary>
    internal const uint FlagUnsupported = 1 << 4;

    /// <summary><c>PARSE_ACCEPTED</c>.</summary>
    internal const uint ParseAccepted = 0;

    /// <summary><c>PARSE_REJECTED</c> — §2.7 (c) row 7.</summary>
    internal const uint ParseRejected = 1;

    /// <summary>
    /// <c>VALUE_HEADER_BYTES</c> — magic, cell count and pool length, before the four planes.
    /// </summary>
    internal const int ValueHeaderBytes = 12;
}

/// <summary>A little-endian writer over a growable buffer — <c>wire::Writer</c>'s mirror.</summary>
internal sealed class WireWriter
{
    private readonly ArrayBufferWriter<byte> _buffer;

    /// <summary>Starts a blob with its magic word already written.</summary>
    /// <param name="magic">One of <see cref="ShimWire"/>'s magics.</param>
    /// <param name="capacity">An initial capacity hint; growth is the writer's own.</param>
    internal WireWriter(uint magic, int capacity = 256)
    {
        _buffer = new ArrayBufferWriter<byte>(capacity);
        UInt32(magic);
    }

    /// <summary>Everything written so far, in order.</summary>
    internal ReadOnlySpan<byte> Written => _buffer.WrittenSpan;

    /// <summary>Writes one byte.</summary>
    /// <param name="value">The byte.</param>
    internal void UInt8(byte value)
    {
        _buffer.GetSpan(1)[0] = value;
        _buffer.Advance(1);
    }

    /// <summary>Writes a little-endian <c>u32</c>.</summary>
    /// <param name="value">The word.</param>
    internal void UInt32(uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(_buffer.GetSpan(sizeof(uint)), value);
        _buffer.Advance(sizeof(uint));
    }

    /// <summary>Writes a little-endian <c>i64</c>.</summary>
    /// <param name="value">The word.</param>
    internal void Int64(long value)
    {
        BinaryPrimitives.WriteInt64LittleEndian(_buffer.GetSpan(sizeof(long)), value);
        _buffer.Advance(sizeof(long));
    }

    /// <summary>Writes a little-endian <c>u64</c>.</summary>
    /// <param name="value">The word.</param>
    internal void UInt64(ulong value)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(_buffer.GetSpan(sizeof(ulong)), value);
        _buffer.Advance(sizeof(ulong));
    }

    /// <summary>Writes an IEEE-754 <c>f64</c>, bit for bit.</summary>
    /// <param name="value">The number, unrounded and unnormalised.</param>
    internal void Double(double value)
    {
        BinaryPrimitives.WriteDoubleLittleEndian(_buffer.GetSpan(sizeof(double)), value);
        _buffer.Advance(sizeof(double));
    }

    /// <summary>Writes raw bytes with no length prefix — a plane the header already sized.</summary>
    /// <param name="value">The bytes.</param>
    internal void Raw(ReadOnlySpan<byte> value)
    {
        value.CopyTo(_buffer.GetSpan(value.Length));
        _buffer.Advance(value.Length);
    }

    /// <summary>
    /// Writes a length-prefixed UTF-8 string. The prefix counts <b>bytes</b>, not characters —
    /// <c>wire::Writer::string</c> writes <c>v.len()</c>, which is Rust's byte length.
    /// </summary>
    /// <param name="value">The characters.</param>
    internal void Utf8(string value)
    {
        int count = Encoding.UTF8.GetByteCount(value);
        UInt32((uint)count);
        Encoding.UTF8.GetBytes(value, _buffer.GetSpan(count));
        _buffer.Advance(count);
    }
}

/// <summary>
/// A bounds-checked little-endian reader over a shim-allocated buffer — <c>wire::Reader</c>'s
/// mirror, and the boundary where a malformed response becomes a fault rather than a bad read.
/// </summary>
/// <remarks>
/// Every read is checked and a short buffer raises <see cref="RecalcEngineException"/>. That is
/// FS-11 §3.7's fault row applied in the one direction the shim's own reader cannot cover: the
/// shim bounds-checks what Rendlio sends it, this bounds-checks what it sends back, and neither
/// side can walk off the end of the other's allocation.
/// </remarks>
internal ref struct WireReader
{
    private readonly ReadOnlySpan<byte> _buffer;
    private readonly string _payload;
    private int _at;

    /// <summary>Opens a reader over one response.</summary>
    /// <param name="buffer">The bytes, borrowed from the shim's allocation.</param>
    /// <param name="payload">What the buffer is, for the fault message.</param>
    internal WireReader(ReadOnlySpan<byte> buffer, string payload)
    {
        _buffer = buffer;
        _payload = payload;
        _at = 0;
    }

    /// <summary>Whether the reader sits exactly at the end of the buffer.</summary>
    internal readonly bool AtEnd => _at == _buffer.Length;

    /// <summary>Reads the magic word and refuses any other.</summary>
    /// <param name="want">The expected magic.</param>
    internal void ExpectMagic(uint want)
    {
        uint got = UInt32();
        if (got != want)
        {
            throw new RecalcEngineException(
                "the shim response (" + _payload + ") opens with magic 0x"
                + got.ToString("X8", CultureInfo.InvariantCulture) + " where 0x"
                + want.ToString("X8", CultureInfo.InvariantCulture) + " was expected; the managed codec "
                + "and native/rendlio-recalc-shim/src/wire.rs describe different formats");
        }
    }

    /// <summary>Reads one byte.</summary>
    /// <returns>The byte.</returns>
    internal byte UInt8() => Take(1)[0];

    /// <summary>Reads a little-endian <c>u32</c>.</summary>
    /// <returns>The word.</returns>
    internal uint UInt32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(sizeof(uint)));

    /// <summary>Reads a little-endian <c>i32</c>.</summary>
    /// <returns>The word.</returns>
    internal int Int32() => BinaryPrimitives.ReadInt32LittleEndian(Take(sizeof(int)));

    /// <summary>Reads an IEEE-754 <c>f64</c>, bit for bit.</summary>
    /// <returns>The number.</returns>
    internal double Double() => BinaryPrimitives.ReadDoubleLittleEndian(Take(sizeof(double)));

    /// <summary>Reads a run of raw bytes.</summary>
    /// <param name="count">How many.</param>
    /// <returns>The slice, still borrowed from the shim's allocation.</returns>
    internal ReadOnlySpan<byte> Bytes(int count) => Take(count);

    /// <summary>Everything after what was read: a payload of its own.</summary>
    /// <returns>The bytes.</returns>
    internal ReadOnlySpan<byte> Rest() => Take(_buffer.Length - _at);

    /// <summary>Reads a length-prefixed UTF-8 string.</summary>
    /// <returns>The characters.</returns>
    internal string Utf8String() => Encoding.UTF8.GetString(Take(Bounded()));

    /// <summary>
    /// Reads a <c>u32</c> the rest of the buffer has to be able to hold — a byte length, a plane's
    /// item count, or an offset into a plane not yet consumed.
    /// </summary>
    /// <returns>The value, as an index this platform can use.</returns>
    /// <remarks>
    /// <para><b>The conversion is the point.</b> A <c>checked((int)…)</c> on a count the shim
    /// declared raises <see cref="OverflowException"/> above <see cref="int.MaxValue"/>, and this
    /// type's contract is that a response it cannot read is a
    /// <see cref="RecalcEngineException"/> — one type, carrying the payload's name, for every shape
    /// of malformed response. The outcome above <see cref="FormattingEvaluation"/> is the same
    /// either way (§2.7 (g) case 2 catches both), so what this fixes is the type and the message
    /// rather than the behaviour.</para>
    /// <para><b>And it is what keeps a declared count from sizing an allocation.</b> Every value
    /// this reads costs the buffer at least one byte — a string's length prefix counts bytes, a
    /// count of strings costs four bytes each, an offset cannot exceed the pool it indexes — so
    /// bounding it by the bytes that remain refuses <c>0xFFFFFFF0</c> before a caller allocates for
    /// it. The crate's own reader spends a paragraph on the same rule on the request side
    /// (<c>Vec::new()</c> rather than <c>with_capacity</c>); this is that rule on the response side.
    /// The precise check is still the caller's — <c>Slice</c> holds an offset to its own pool — and
    /// this is the one that has to happen before any memory is reserved.</para>
    /// </remarks>
    internal int Bounded()
    {
        uint declared = UInt32();
        int remaining = _buffer.Length - _at;
        if (declared > (uint)remaining)
        {
            throw new RecalcEngineException(
                "the shim response (" + _payload + ") declares a field of "
                + declared.ToString(CultureInfo.InvariantCulture) + " at offset "
                + (_at - sizeof(uint)).ToString(CultureInfo.InvariantCulture) + " and only "
                + remaining.ToString(CultureInfo.InvariantCulture) + " byte(s) follow it; a "
                + "truncated response is a fault (FS-11 §3.7) rather than an allocation sized by "
                + "a number the buffer never backed");
        }

        return (int)declared;
    }

    /// <summary>Refuses a buffer the reader did not consume to its end.</summary>
    /// <remarks>
    /// Trailing bytes mean the two codecs disagree about the payload's shape, which is the same
    /// defect as a truncation and earns the same fault: a reader that stopped early read its
    /// fields at the right offsets by luck rather than by agreement.
    /// </remarks>
    internal readonly void ExpectEnd()
    {
        if (!AtEnd)
        {
            throw new RecalcEngineException(
                "the shim response (" + _payload + ") carries "
                + (_buffer.Length - _at).ToString(CultureInfo.InvariantCulture)
                + " byte(s) past its last field; the managed codec and "
                + "native/rendlio-recalc-shim/src/wire.rs describe different formats");
        }
    }

    private ReadOnlySpan<byte> Take(int count)
    {
        if (count < 0 || _buffer.Length - _at < count)
        {
            throw new RecalcEngineException(
                "the shim response (" + _payload + ") is "
                + _buffer.Length.ToString(CultureInfo.InvariantCulture) + " bytes and a field of "
                + count.ToString(CultureInfo.InvariantCulture) + " byte(s) was asked for at offset "
                + _at.ToString(CultureInfo.InvariantCulture) + "; a truncated response is a fault "
                + "(FS-11 §3.7) rather than a read past the end of the shim's allocation");
        }

        ReadOnlySpan<byte> slice = _buffer.Slice(_at, count);
        _at += count;
        return slice;
    }
}
