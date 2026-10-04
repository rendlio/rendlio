using System.Globalization;

namespace Rendlio.Ooxml;

/// <summary>
/// The FS-12 §5 limits registry, resolved for one run. The record shape is the one FS-12 §5
/// publishes; <see cref="Defaults"/> carries that table's Default column and
/// <see cref="FromEnvironment(Func{string, string?})"/> applies the <c>RENDLIO_MAX_*</c>
/// overrides. A CLI flag beats an environment variable beats the default, so a host applies
/// its flags to the value this returns rather than the other way round.
/// </summary>
/// <param name="MaxFileSizeBytes">Input file size (W8001).</param>
/// <param name="MaxZipEntries">ZIP entry count (W8002).</param>
/// <param name="MaxUncompressedTotal">Total uncompressed bytes across all parts (W8003).</param>
/// <param name="MaxEntryUncompressed">Per-entry uncompressed bytes (W8013).</param>
/// <param name="MaxCompressionRatio">
/// Per-entry compression ratio past <see cref="ResourceLimits.CompressionRatioFloorBytes"/>
/// (W8004). Deflate cannot exceed 1032:1, so this sits just under the format's own ceiling —
/// see FS-12 §3.1 step 5.
/// </param>
/// <param name="MaxXmlDepth">XML element depth (W8010).</param>
/// <param name="MaxSharedStrings">Shared-string entries (W8101).</param>
/// <param name="MaxStringLength">Single string length in characters (W8102).</param>
/// <param name="MaxStyles">Style records (W8103).</param>
/// <param name="MaxMergedRanges">Merged ranges (W8104).</param>
/// <param name="MaxImagesPerSheet">Images per sheet (W8105).</param>
/// <param name="MaxImagePixels">Pixels per image decode (W8106).</param>
/// <param name="MaxSheets">Sheet count (W8107).</param>
/// <param name="MaxUsedRangeCells">Used-range cells across the workbook (W8108).</param>
/// <param name="Timeout">Wall-clock timeout (W8109).</param>
/// <param name="MaxMemoryBytes">Memory soft cap, or <see langword="null"/> for no cap (W8110).</param>
public sealed record ResourceLimits(
    long MaxFileSizeBytes,
    int MaxZipEntries,
    long MaxUncompressedTotal,
    long MaxEntryUncompressed,
    int MaxCompressionRatio,
    int MaxXmlDepth,
    int MaxSharedStrings,
    int MaxStringLength,
    int MaxStyles,
    int MaxMergedRanges,
    int MaxImagesPerSheet,
    long MaxImagePixels,
    int MaxSheets,
    long MaxUsedRangeCells,
    TimeSpan Timeout,
    long? MaxMemoryBytes)
{
    /// <summary>
    /// The compression-ratio floor of FS-12 §3.1 step 5: the ratio guard only fires once an
    /// entry has produced more than this, so a tiny but highly compressible part cannot trip
    /// it.
    /// </summary>
    /// <remarks>
    /// 1 MiB, settled by the FS-12 OPEN-2 measurement: across 704 real workbooks (14,640 parts)
    /// only six parts reach this floor at all, and the worst ratio any of them shows is 22:1.
    /// The floor is what keeps the other 14,634 — <c>printerSettings*.bin</c>, <c>.rels</c>,
    /// small XML — out of the guard entirely.
    /// </remarks>
    public const long CompressionRatioFloorBytes = 1024L * 1024L;

    /// <summary>The Default column of the FS-12 §5 table, outside sandbox mode.</summary>
    public static ResourceLimits Defaults { get; } = new(
        MaxFileSizeBytes: 524_288_000L,
        MaxZipEntries: 10_000,
        MaxUncompressedTotal: 2_147_483_648L,
        MaxEntryUncompressed: 536_870_912L,
        MaxCompressionRatio: 1_000,
        MaxXmlDepth: 128,
        MaxSharedStrings: 2_000_000,
        MaxStringLength: 32_767,
        MaxStyles: 65_490,
        MaxMergedRanges: 100_000,
        MaxImagesPerSheet: 1_000,
        MaxImagePixels: 100_000_000L,
        MaxSheets: 1_000,
        MaxUsedRangeCells: 50_000_000L,
        Timeout: TimeSpan.FromSeconds(300),
        MaxMemoryBytes: null);

    /// <summary>
    /// The defaults under <c>RENDLIO_SANDBOX=1</c>. FS-12 §5 tightens exactly one default in
    /// sandbox mode — the timeout, to 60 s; the lower file-size cap and the memory cap the
    /// playground also wants are set by the host through the ordinary environment overrides
    /// (§16 item 5), not baked in here. Everything else §16 hardens is an option or a
    /// capability rather than a limit, and lives on <see cref="SandboxPolicy"/>.
    /// </summary>
    public static ResourceLimits SandboxDefaults { get; } = Defaults with { Timeout = TimeSpan.FromSeconds(60) };

    /// <summary>
    /// Applies the <c>RENDLIO_MAX_*</c> overrides of FS-12 §5 over the defaults.
    /// </summary>
    /// <param name="lookup">
    /// Reads one environment variable, returning <see langword="null"/> when it is not set.
    /// Injected rather than read from the process so the resolution is a pure function of its
    /// input — the same reason FS-00 §3 R4 keeps ambient state out of the engine.
    /// </param>
    /// <returns>The limits for the run, before any CLI flag is applied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="lookup"/> is null.</exception>
    /// <exception cref="LimitOverrideException">An override is set to a value that is not a positive integer.</exception>
    public static ResourceLimits FromEnvironment(Func<string, string?> lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);

        // §16: the flag has one reader, SandboxPolicy — so which defaults apply here and which
        // options the deny-list refuses there can never disagree about what "sandboxed" means.
        ResourceLimits limits = SandboxPolicy.FromEnvironment(lookup).IsEnabled ? SandboxDefaults : Defaults;

        return limits with
        {
            MaxFileSizeBytes = Int64(lookup, LimitKind.FileSize, limits.MaxFileSizeBytes),
            MaxZipEntries = Int32(lookup, LimitKind.ZipEntries, limits.MaxZipEntries),
            MaxUncompressedTotal = Int64(lookup, LimitKind.UncompressedTotal, limits.MaxUncompressedTotal),
            MaxEntryUncompressed = Int64(lookup, LimitKind.EntryUncompressed, limits.MaxEntryUncompressed),
            MaxCompressionRatio = Int32(lookup, LimitKind.CompressionRatio, limits.MaxCompressionRatio),
            MaxXmlDepth = Int32(lookup, LimitKind.XmlDepth, limits.MaxXmlDepth),
            MaxSharedStrings = Int32(lookup, LimitKind.SharedStrings, limits.MaxSharedStrings),
            MaxStringLength = Int32(lookup, LimitKind.StringLength, limits.MaxStringLength),
            MaxStyles = Int32(lookup, LimitKind.Styles, limits.MaxStyles),
            MaxMergedRanges = Int32(lookup, LimitKind.MergedRanges, limits.MaxMergedRanges),
            MaxImagesPerSheet = Int32(lookup, LimitKind.ImagesPerSheet, limits.MaxImagesPerSheet),
            MaxImagePixels = Int64(lookup, LimitKind.ImagePixels, limits.MaxImagePixels),
            MaxSheets = Int32(lookup, LimitKind.Sheets, limits.MaxSheets),
            MaxUsedRangeCells = Int64(lookup, LimitKind.UsedRangeCells, limits.MaxUsedRangeCells),
            Timeout = Seconds(lookup, limits.Timeout),
            MaxMemoryBytes = OptionalInt64(lookup, LimitKind.Memory, limits.MaxMemoryBytes),
        };
    }

    /// <summary>
    /// Applies the overrides found in this process's environment. The one place the engine
    /// reads ambient state, and it reads it exactly once, at the boundary.
    /// </summary>
    /// <returns>The limits for the run, before any CLI flag is applied.</returns>
    /// <exception cref="LimitOverrideException">An override is set to a value that is not a positive integer.</exception>
    public static ResourceLimits FromProcessEnvironment() =>
        FromEnvironment(static name => Environment.GetEnvironmentVariable(name));

    /// <summary>The value of one limit as a count, for the rows a caller wants to read generically.</summary>
    /// <param name="kind">The limit.</param>
    /// <returns>The configured value; the timeout in whole seconds, and 0 when the memory cap is unset.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a declared value.</exception>
    public long Value(LimitKind kind) => kind switch
    {
        LimitKind.FileSize => MaxFileSizeBytes,
        LimitKind.ZipEntries => MaxZipEntries,
        LimitKind.UncompressedTotal => MaxUncompressedTotal,
        LimitKind.EntryUncompressed => MaxEntryUncompressed,
        LimitKind.CompressionRatio => MaxCompressionRatio,
        LimitKind.XmlDepth => MaxXmlDepth,
        LimitKind.SharedStrings => MaxSharedStrings,
        LimitKind.StringLength => MaxStringLength,
        LimitKind.Styles => MaxStyles,
        LimitKind.MergedRanges => MaxMergedRanges,
        LimitKind.ImagesPerSheet => MaxImagesPerSheet,
        LimitKind.ImagePixels => MaxImagePixels,
        LimitKind.Sheets => MaxSheets,
        LimitKind.UsedRangeCells => MaxUsedRangeCells,
        LimitKind.Timeout => (long)Timeout.TotalSeconds,
        LimitKind.Memory => MaxMemoryBytes ?? 0L,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static long Int64(Func<string, string?> lookup, LimitKind kind, long fallback) =>
        OptionalInt64(lookup, kind, fallback) ?? fallback;

    private static int Int32(Func<string, string?> lookup, LimitKind kind, int fallback)
    {
        long? value = OptionalInt64(lookup, kind, null);
        if (value is null)
        {
            return fallback;
        }

        // An override above int.MaxValue cannot be honoured for an int-typed row, and silently
        // clamping it would be exactly the "silent approximation" FS-00 §10 forbids.
        return value.Value <= int.MaxValue
            ? (int)value.Value
            : throw LimitOverrideException.OutOfRange(
                ResourceLimitRegistry.For(kind).EnvironmentVariable,
                lookup(ResourceLimitRegistry.For(kind).EnvironmentVariable) ?? string.Empty,
                int.MaxValue);
    }

    /// <summary>
    /// The largest <c>RENDLIO_TIMEOUT</c> Rendlio accepts, in seconds (just under 49.7 days).
    /// FS-12 §8 item 3 backs the deadline with a watchdog built on
    /// <see cref="CancellationTokenSource"/>, whose delay cannot exceed
    /// <see cref="uint.MaxValue"/> − 1 milliseconds — so a larger value is not a longer timeout,
    /// it is a governor that cannot be constructed.
    /// </summary>
    public const long MaxTimeoutSeconds = (uint.MaxValue - 1) / 1000;

    private static TimeSpan Seconds(Func<string, string?> lookup, TimeSpan fallback)
    {
        long? seconds = OptionalInt64(lookup, LimitKind.Timeout, null);
        if (seconds is null)
        {
            return fallback;
        }

        // FS-12 §5 puts "within the range of the row's type" on the usage-error side of the
        // line, so the ceiling is enforced here rather than left to surface as an
        // ArgumentOutOfRangeException from TimeSpan.FromSeconds or from the watchdog's timer.
        if (seconds.Value > MaxTimeoutSeconds)
        {
            string variable = ResourceLimitRegistry.For(LimitKind.Timeout).EnvironmentVariable;
            throw LimitOverrideException.OutOfRange(
                variable,
                lookup(variable) ?? string.Empty,
                MaxTimeoutSeconds);
        }

        return TimeSpan.FromSeconds(seconds.Value);
    }

    private static long? OptionalInt64(Func<string, string?> lookup, LimitKind kind, long? fallback)
    {
        string variable = ResourceLimitRegistry.For(kind).EnvironmentVariable;
        string? raw = lookup(variable);

        // Unset and set-to-empty are the same thing on Windows, so both mean "use the default".
        if (string.IsNullOrEmpty(raw))
        {
            return fallback;
        }

        return long.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out long value) && value > 0
            ? value
            : throw LimitOverrideException.Unparseable(variable, raw);
    }
}
