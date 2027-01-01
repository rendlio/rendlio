using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Rendlio.Recalc;

/// <summary>
/// An engine-allocated buffer — FS-11 §5.2's <c>RBuf</c>, and the shim's
/// <c>native/rendlio-recalc-shim/src/lib.rs</c> <c>#[repr(C)]</c> struct field for field.
/// </summary>
/// <remarks>
/// <para><b>Freed only by <c>rendlio_recalc_v1_free</c></b> (FS-11 §5.2): the memory is Rust's, its
/// capacity is Rust's allocator's business, and the third field is here because the struct has
/// three — reading it is never necessary and dropping it would misalign nothing but would make
/// this declaration a different type from the one the shim returns.</para>
/// <para>The one call that writes a non-empty buffer beside a <em>nonzero</em> status is the
/// analysis form of <c>rendlio_recalc_v1_evaluate_formatting</c>, and that is the point of that
/// form: the status says the rule is refused and the payload says every reason. So the free is in
/// a <c>finally</c> on every path and never behind a success check.</para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
internal struct RBuf
{
    /// <summary>The bytes, or null.</summary>
    public nint Ptr;

    /// <summary>How many bytes are readable at <see cref="Ptr"/>.</summary>
    public nuint Len;

    /// <summary>The Rust allocation's capacity. Never read on this side.</summary>
    public nuint Cap;
}

/// <summary>
/// The engine handle <c>rendlio_recalc_v1_create</c> returns, released by
/// <c>rendlio_recalc_v1_destroy</c>.
/// </summary>
/// <remarks>
/// A <see cref="SafeHandle"/> rather than a raw pointer for two reasons the FS cares about. A
/// conversion cancelled between <c>create</c> and the adapter taking ownership would otherwise leak
/// a live engine — not managed memory, but the engine's whole workbook model, once per cancelled
/// conversion in a host that embeds Rendlio Sheets. And every call that takes one is kept alive for
/// the duration of the call by the marshaller's own ref-count, so a handle cannot be finalised
/// underneath an in-flight ABI call.
/// </remarks>
internal sealed class ShimEngineHandle : SafeHandle
{
    /// <summary>An unowned handle — what a failed <c>create</c> leaves behind.</summary>
    internal ShimEngineHandle()
        : base(nint.Zero, ownsHandle: true)
    {
    }

    /// <inheritdoc/>
    public override bool IsInvalid => handle == nint.Zero;

    /// <summary>Takes ownership of a pointer <c>create</c> produced.</summary>
    /// <param name="value">The handle.</param>
    internal void Adopt(nint value) => SetHandle(value);

    /// <inheritdoc/>
    protected override bool ReleaseHandle()
    {
        ShimAbi.Destroy(handle);
        return true;
    }
}

/// <summary>
/// The workbook handle <c>rendlio_recalc_v1_load_workbook</c> returns, released by
/// <c>rendlio_recalc_v1_destroy_wb</c>.
/// </summary>
internal sealed class ShimWorkbookHandle : SafeHandle
{
    /// <summary>An unowned handle — what a failed load leaves behind.</summary>
    internal ShimWorkbookHandle()
        : base(nint.Zero, ownsHandle: true)
    {
    }

    /// <inheritdoc/>
    public override bool IsInvalid => handle == nint.Zero;

    /// <summary>Takes ownership of a pointer <c>load_workbook</c> produced.</summary>
    /// <param name="value">The handle.</param>
    internal void Adopt(nint value) => SetHandle(value);

    /// <inheritdoc/>
    protected override bool ReleaseHandle()
    {
        ShimAbi.DestroyWorkbook(handle);
        return true;
    }
}

/// <summary>The formulas of a workbook: <c>rendlio_recalc_v1_destroy_formulas</c> on release.</summary>
internal sealed class ShimFormulasHandle : SafeHandle
{
    /// <summary>Creates an empty handle for the adapter to fill.</summary>
    internal ShimFormulasHandle()
        : base(nint.Zero, ownsHandle: true)
    {
    }

    /// <inheritdoc/>
    public override bool IsInvalid => handle == nint.Zero;

    /// <summary>Takes ownership of a pointer the shim returned.</summary>
    /// <param name="value">The pointer.</param>
    internal void Adopt(nint value) => SetHandle(value);

    /// <inheritdoc/>
    protected override bool ReleaseHandle()
    {
        ShimAbi.DestroyFormulas(handle);
        return true;
    }
}

/// <summary>
/// FS-11 §5.2's C ABI, as this assembly calls it. <b>The only native code of our own the product
/// calls</b>: FS-12 §13's allowlist admits it, <c>Rendlio.Text</c>'s bindings and one question to the
/// operating system in <c>Rendlio.Engine</c>, and RENDLIO001 enforces that.
/// </summary>
/// <remarks>
/// <para><b>Source-generated marshalling</b> (<c>[LibraryImport]</c>) rather than
/// <c>[DllImport]</c>: the stubs are ordinary C# the compiler can see, there is no runtime IL
/// emission, and every buffer parameter is pinned by generated <c>fixed</c> rather than by a
/// marshaller decision. <c>SetLastError</c> is deliberately absent — the shim reports through
/// <c>rendlio_recalc_v1_last_error</c> and never through the platform's error slot, so asking for
/// it would cost a call per call and read a value nothing writes.</para>
/// <para><b>Every entry point is <c>extern "C"</c></b>, so the convention is stated rather than
/// defaulted: the platform default on x86 Windows is <c>stdcall</c>, and while none of FS-11
/// §5.3's four shipping RIDs is x86, a convention that is right by accident is one edit from being
/// wrong.</para>
/// <para><b>Handles cross as <see cref="SafeHandle"/>s</b>, so the marshaller holds a ref-count for
/// the duration of each call. The two <c>destroy</c> entry points are the exception and take the
/// raw pointer, because they are called from <see cref="SafeHandle.ReleaseHandle"/> — the one
/// place where a <see cref="SafeHandle"/> cannot be handed to a marshaller that would ref-count
/// it.</para>
/// <para><b>No <c>DefaultDllImportSearchPaths</c>.</b> It would be inert: <see cref="ShimLibrary"/>
/// installs a resolver that answers with an <em>absolute</em> path it has already confirmed exists,
/// so the platform's own search order is never consulted for this library — and an attribute
/// declaring a search order nothing walks reads as a security control that is doing something.</para>
/// </remarks>
internal static partial class ShimAbi
{
    /// <summary>The call succeeded.</summary>
    internal const int Ok = 0;

    /// <summary>A null pointer or an out-of-range handle id.</summary>
    internal const int ErrArgument = 1;

    /// <summary>A request blob the shim could not read: wrong magic, truncated, bad UTF-8.</summary>
    internal const int ErrWire = 2;

    /// <summary>An engine fault — FS-11 §3.7's row; §2.7 (g) case 2 in this scope.</summary>
    internal const int ErrEngine = 3;

    /// <summary>
    /// A <b>per-rule refusal</b>, not a fault — FS-11 §2.7 (c) rows 3 to 7, read before anything
    /// else (§5.2).
    /// </summary>
    internal const int ErrRefused = 4;

    /// <summary>A structural-limit breach — §2.7 (c) row 8's three maxima.</summary>
    internal const int ErrLimit = 5;

    /// <summary>
    /// A panic caught at the ABI boundary — FS-11 §3.7's fault row, and never an abort. The shim's
    /// <c>guard</c> is what makes this a status rather than a process that dies with no output, no
    /// compat report and none of §3.7's exit codes.
    /// </summary>
    internal const int ErrPanic = 6;

    /// <summary>Creates an engine from an options blob.</summary>
    /// <param name="options">The <c>MAGIC_OPTIONS</c> blob.</param>
    /// <param name="length">Its byte length.</param>
    /// <param name="engine">The engine pointer, on <see cref="Ok"/>.</param>
    /// <returns>An ABI status.</returns>
    [LibraryImport(ShimLibrary.Name, EntryPoint = "rendlio_recalc_v1_create")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int Create(ReadOnlySpan<byte> options, nuint length, out nint engine);

    /// <summary>Releases an engine handle. Null-tolerant.</summary>
    /// <param name="engine">The raw handle.</param>
    [LibraryImport(ShimLibrary.Name, EntryPoint = "rendlio_recalc_v1_destroy")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void Destroy(nint engine);

    /// <summary>Releases a workbook handle. Null-tolerant.</summary>
    /// <param name="workbook">The raw handle.</param>
    [LibraryImport(ShimLibrary.Name, EntryPoint = "rendlio_recalc_v1_destroy_wb")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void DestroyWorkbook(nint workbook);

    /// <summary>Frees an engine-allocated buffer. Idempotent against the same <see cref="RBuf"/>.</summary>
    /// <param name="buffer">The buffer, nulled in place.</param>
    [LibraryImport(ShimLibrary.Name, EntryPoint = "rendlio_recalc_v1_free")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void Free(ref RBuf buffer);

    /// <summary>The message behind the last nonzero status, UTF-8, not NUL-terminated.</summary>
    /// <param name="engine">The engine handle.</param>
    /// <param name="buffer">The message.</param>
    /// <returns>An ABI status.</returns>
    [LibraryImport(ShimLibrary.Name, EntryPoint = "rendlio_recalc_v1_last_error")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int LastError(ShimEngineHandle engine, out RBuf buffer);

    /// <summary>The engine's identity — FS-11 §4's <c>EngineInfo</c>.</summary>
    /// <param name="engine">The engine handle.</param>
    /// <param name="buffer">The <c>MAGIC_ENGINE_INFO</c> payload.</param>
    /// <returns>An ABI status.</returns>
    [LibraryImport(ShimLibrary.Name, EntryPoint = "rendlio_recalc_v1_engine_info")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int EngineInfo(ShimEngineHandle engine, out RBuf buffer);

    /// <summary>Every function name the engine has registered, one per line.</summary>
    /// <param name="engine">The engine handle.</param>
    /// <param name="buffer">UTF-8 <c>namespace</c>-tab-<c>name</c> lines, sorted.</param>
    /// <returns>An ABI status.</returns>
    [LibraryImport(ShimLibrary.Name, EntryPoint = "rendlio_recalc_v1_supported_functions")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int SupportedFunctions(ShimEngineHandle engine, out RBuf buffer);

    /// <summary>Builds the values-only model.</summary>
    /// <param name="engine">The engine handle.</param>
    /// <param name="blob">The <c>MAGIC_WORKBOOK</c> snapshot.</param>
    /// <param name="length">Its byte length.</param>
    /// <param name="workbook">The workbook pointer, on <see cref="Ok"/>.</param>
    /// <returns>An ABI status.</returns>
    [LibraryImport(ShimLibrary.Name, EntryPoint = "rendlio_recalc_v1_load_workbook")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int LoadWorkbook(
        ShimEngineHandle engine,
        ReadOnlySpan<byte> blob,
        nuint length,
        out nint workbook);

    /// <summary>
    /// The formatting scope's one entry point (FS-11 §5.2, OPEN-15). The request's cell list
    /// selects the analysis form from the evaluating one.
    /// </summary>
    /// <param name="workbook">The workbook handle.</param>
    /// <param name="request">The <c>MAGIC_FORMATTING</c> request.</param>
    /// <param name="length">Its byte length.</param>
    /// <param name="buffer">The response — a <c>MAGIC_PREPARED</c> or <c>MAGIC_VALUES</c> payload.</param>
    /// <returns>An ABI status.</returns>
    [LibraryImport(ShimLibrary.Name, EntryPoint = "rendlio_recalc_v1_evaluate_formatting")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int EvaluateFormatting(
        ShimWorkbookHandle workbook,
        ReadOnlySpan<byte> request,
        nuint length,
        out RBuf buffer);

    /// <summary>Takes the formulas of a workbook, and reads none of them yet (FS-11 §3).</summary>
    /// <param name="engine">The engine handle.</param>
    /// <param name="blob">The <c>MAGIC_FORMULAS</c> request.</param>
    /// <param name="length">Its byte length.</param>
    /// <param name="formulas">The formulas' pointer, on <see cref="Ok"/>.</param>
    /// <returns>An ABI status.</returns>
    [LibraryImport(ShimLibrary.Name, EntryPoint = "rendlio_recalc_v1_load_formulas")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int LoadFormulas(
        ShimEngineHandle engine,
        ReadOnlySpan<byte> blob,
        nuint length,
        out nint formulas);

    /// <summary>Reads some of the formulas, and puts them in order once all are read.</summary>
    /// <param name="formulas">The handle.</param>
    /// <param name="buffer">Empty while there is more to do, then the <c>MAGIC_FACTS</c> payload.</param>
    /// <returns>An ABI status.</returns>
    [LibraryImport(ShimLibrary.Name, EntryPoint = "rendlio_recalc_v1_read_formulas")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int ReadFormulas(ShimFormulasHandle formulas, out RBuf buffer);

    /// <summary>Calculates the next formulas.</summary>
    /// <param name="formulas">The handle.</param>
    /// <param name="count">How many at most.</param>
    /// <param name="texts">The <c>MAGIC_TEXTS</c> answers to what the last call asked, or nothing.</param>
    /// <param name="length">The length of <paramref name="texts"/>.</param>
    /// <param name="buffer">The <c>MAGIC_RESULTS</c> payload, empty but for its counts once all are done.</param>
    /// <returns>An ABI status.</returns>
    [LibraryImport(ShimLibrary.Name, EntryPoint = "rendlio_recalc_v1_calculate")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int Calculate(
        ShimFormulasHandle formulas,
        uint count,
        ReadOnlySpan<byte> texts,
        nuint length,
        out RBuf buffer);

    /// <summary>Releases the formulas of a workbook. Null-tolerant.</summary>
    /// <param name="formulas">The raw handle.</param>
    [LibraryImport(ShimLibrary.Name, EntryPoint = "rendlio_recalc_v1_destroy_formulas")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void DestroyFormulas(nint formulas);

    /// <summary>
    /// Copies an engine-allocated buffer into managed memory and frees it, whatever happened.
    /// </summary>
    /// <param name="buffer">The buffer, freed and nulled before this returns.</param>
    /// <returns>The bytes, or an empty array for a buffer the shim left empty.</returns>
    /// <remarks>
    /// A copy rather than a <see cref="ReadOnlySpan{T}"/> over the shim's allocation, deliberately:
    /// the decoders build strings and lists from it, and a span that outlived the <c>free</c> would
    /// be a use-after-free inside a payload reader. What crosses is one batch's values or one
    /// analysis's fields — kilobytes — so the copy is not on the path ADR-019 decision 5 shaped the
    /// format to keep cheap.
    /// </remarks>
    internal static byte[] Drain(ref RBuf buffer)
    {
        try
        {
            if (buffer.Ptr == nint.Zero || buffer.Len == 0)
            {
                return [];
            }

            if (buffer.Len > (nuint)int.MaxValue)
            {
                // A corrupt RBuf, and the one shape the free below cannot make safe on its own: a
                // `checked` cast would raise OverflowException out of TryCreate, which FS-11 §2.7
                // (g) case 1 says answers with a detail instead. Same type as every other
                // malformed-response fault, and the buffer is still freed on the way out.
                throw new RecalcEngineException(
                    "the shim returned a buffer of "
                    + buffer.Len.ToString(CultureInfo.InvariantCulture)
                    + " bytes, which is past what a managed array can hold; FS-11 §5.2's payloads "
                    + "are one analysis or one batch of values");
            }

            byte[] bytes = new byte[(int)buffer.Len];
            Marshal.Copy(buffer.Ptr, bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            Free(ref buffer);
        }
    }
}
