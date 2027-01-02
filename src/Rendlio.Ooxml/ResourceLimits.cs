using System.Globalization;

namespace Rendlio.Ooxml;

/// <summary>
/// The FS-12 §5 limits registry, resolved for one run. The record shape is the one FS-12 §5
/// publishes; <see cref="Defaults"/> carries that table's Default column and
/// <see cref="FromEnvironment(Func{string, string?})"/> applies the <c>RENDLIO_MAX_*</c>
/// overrides. A CLI flag beats an environment variable beats the default, so a host applies
/// its flags to the value this returns rather than the other way round.
/// </summary>
/// <remarks>
/// <b>Resolved here, spent wherever the FS module that owns the limit spends it.</b> Most rows are
/// enforced by <see cref="ResourceGovernor"/> inside this assembly; the three <c>MaxCf*</c> rows
/// are FS-04 §8's and are enforced by <c>Rendlio.Layout</c>'s conditional-formatting front, and
/// <see cref="MaxPages"/> and <see cref="MaxGridEntries"/> are FS-12's own rows spent by that
/// assembly's FS-03 §6.3 pagination pass — all of them take the record this resolution produces
/// rather than reading a variable of their own. That is the point of putting them here: FS-12 §5's
/// precedence — flag, then environment, then default — is applied once, in one place, for every
/// limit the engine has.
/// </remarks>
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
/// <param name="MaxStringLength">
/// Single string length in characters (W8102). In the text of a cell or a header an escape such as
/// <c>_x000D_</c> is one character.
/// </param>
/// <param name="MaxStyles">Style records, in each table of the style part by itself (W8103).</param>
/// <param name="MaxMergedRanges">Merged ranges per sheet (W8104).</param>
/// <param name="MaxImagesPerSheet">Images per sheet (W8105).</param>
/// <param name="MaxImagePixels">Pixels per image decode (W8106).</param>
/// <param name="MaxSheets">Sheet count (W8107).</param>
/// <param name="MaxUsedRangeCells">
/// Cells across the workbook (W8108): of those the file states, and again of those of its pages. No longer the
/// rectangle of the used range, after which it is named.
/// </param>
/// <param name="MaxPages">
/// Pages the workbook paginates to, summed across its sheets and print areas (W8113; FS-03 §6.3).
/// </param>
/// <param name="MaxGridEntries">
/// Rows and columns the layout stage materialises, summed over every print area's grid across the
/// workbook (W8114; FS-03 §6.3).
/// </param>
/// <param name="MaxEditedPixels">
/// Pixels of cropped, mirrored, turned, cut and recoloured pictures the layout stage writes again, and of the
/// effects it paints, summed over the workbook without the first edit of each photograph and the first reading of
/// each picture it paints with (W8115; FS-03 §14.1, §14.5).
/// </param>
/// <param name="MaxPageContentBytes">
/// Bytes of the content of one page of a PDF, before it is packed (W8116). One block of memory holds it, so more than
/// 2,147,483,591 count as that many.
/// </param>
/// <param name="Timeout">Wall-clock timeout (W8109).</param>
/// <param name="MaxMemoryBytes">Memory soft cap, or <see langword="null"/> for no cap (W8110).</param>
/// <param name="MaxCfRulesPerSheet">Conditional-format rules per sheet (FS-04 §8, W2512).</param>
/// <param name="MaxCfStatsDomainCells">
/// Cells in one conditional-format rule's statistics domain (FS-04 §8, W2512).
/// </param>
/// <param name="MaxCfEvaluations">
/// Conditional-format (rule × cell) evaluations per sheet (FS-04 §8, W2512).
/// </param>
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
    int MaxPages,
    long MaxGridEntries,
    long MaxEditedPixels,
    long MaxPageContentBytes,
    TimeSpan Timeout,
    long? MaxMemoryBytes,
    int MaxCfRulesPerSheet,
    long MaxCfStatsDomainCells,
    long MaxCfEvaluations)
{
    /// <summary>
    /// The compression-ratio floor of FS-12 §3.1 step 5: the ratio guard only fires once an
    /// entry has produced more than this, so a tiny but highly compressible part cannot trip
    /// it.
    /// </summary>
    /// <remarks>
    /// 1 MiB, settled by measurement rather than choice; FS-12 §3.1 "Calibration of the ratio
    /// guard" carries the evidence and the reasoning.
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
        MaxPages: 10_000,
        MaxGridEntries: 10_000_000L,
        MaxEditedPixels: 500_000_000L,
        MaxPageContentBytes: 1_073_741_824L,
        Timeout: TimeSpan.FromSeconds(300),
        MaxMemoryBytes: null,
        MaxCfRulesPerSheet: 65_536,
        MaxCfStatsDomainCells: 4_000_000L,
        MaxCfEvaluations: 10_000_000L);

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
            MaxPages = Int32(lookup, LimitKind.Pages, limits.MaxPages),
            MaxGridEntries = Int64(lookup, LimitKind.GridEntries, limits.MaxGridEntries),
            MaxEditedPixels = Int64(lookup, LimitKind.EditedPixels, limits.MaxEditedPixels),
            MaxPageContentBytes = Int64(lookup, LimitKind.PageContent, limits.MaxPageContentBytes),
            Timeout = Seconds(lookup, limits.Timeout),
            MaxMemoryBytes = OptionalInt64(lookup, LimitKind.Memory, limits.MaxMemoryBytes),
            MaxCfRulesPerSheet = Int32(lookup, LimitKind.CfRulesPerSheet, limits.MaxCfRulesPerSheet),
            MaxCfStatsDomainCells =
                Int64(lookup, LimitKind.CfStatsDomainCells, limits.MaxCfStatsDomainCells),
            MaxCfEvaluations = Int64(lookup, LimitKind.CfEvaluations, limits.MaxCfEvaluations),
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

    /// <summary>
    /// The <c>--max-memory</c> flag, spelled as FS-10 §2 spells it. The one row of the FS-12 §5
    /// table this type resolves from a flag as well as from a variable, so the spelling the
    /// parser matches, the spelling a usage error names and the spelling
    /// <see cref="SandboxPolicy.Validate(string, string?)"/> would be asked about are one string.
    /// </summary>
    public const string MaxMemoryFlag = "--max-memory";

    /// <summary>
    /// Bytes in the megabyte <see cref="MaxMemoryFlag"/> counts in. The flag's unit is megabytes
    /// (FS-10 §2, FS-14's <c>MaxMemoryMegabytes</c>) where <c>RENDLIO_MAX_MEMORY</c>'s is bytes (FS-12
    /// §5), and this is the only place the two are converted between.
    /// </summary>
    public const long BytesPerMegabyte = 1024L * 1024L;

    /// <summary>
    /// The largest <see cref="MaxMemoryFlag"/> value Rendlio accepts, in megabytes. Above this
    /// the byte count would not fit in <see cref="MaxMemoryBytes"/>, so a larger value is not a
    /// larger cap — it is a cap that cannot be represented. FS-12 §5 puts "within the range of
    /// the row's type" on the usage-error side of the line, the same reading
    /// <see cref="MaxTimeoutSeconds"/> applies to <c>RENDLIO_TIMEOUT</c>.
    /// </summary>
    public const long MaxMemoryMegabytes = long.MaxValue / BytesPerMegabyte;

    /// <summary>
    /// Applies the <c>--max-memory</c> flag over this registry — the strongest of FS-12 §5's
    /// three precedence levels, so a host calls this on what
    /// <see cref="FromEnvironment(Func{string, string?})"/> returned and gets
    /// "flag &gt; environment &gt; default" by construction.
    /// </summary>
    /// <param name="megabytes">
    /// The flag's argument exactly as the command line carried it, or <see langword="null"/>
    /// when the flag was not passed. Read by FS-12 §5's rule: ASCII digits only, invariant
    /// culture, strictly positive, no sign, no separators, no radix prefix.
    /// </param>
    /// <returns>
    /// This registry with the flag applied, or this registry unchanged when the flag was absent.
    /// </returns>
    /// <exception cref="LimitOverrideException">
    /// The argument is not a positive whole number of megabytes, or is larger than
    /// <see cref="MaxMemoryMegabytes"/>. FS-12 §5 makes that a usage error, exit 3.
    /// </exception>
    /// <remarks>
    /// The empty string is a usage error here where it means "unset" for an environment variable.
    /// §5 grants that carve-out for a stated reason — clearing a variable is how a host removes
    /// one, and on Windows unset and empty are indistinguishable — and neither half of it is true
    /// of argv, which distinguishes a flag that was not passed from one passed with nothing after
    /// it. So the general rule applies, and an operator who asked for a cap and mistyped its value
    /// is told rather than converted without one.
    /// </remarks>
    public ResourceLimits WithMaxMemoryFlag(string? megabytes)
    {
        if (megabytes is null)
        {
            return this;
        }

        if (!long.TryParse(megabytes, NumberStyles.None, CultureInfo.InvariantCulture, out long value)
            || value <= 0)
        {
            throw LimitOverrideException.Unparseable(MaxMemoryFlag, megabytes);
        }

        return WithMaxMemoryMegabytes(value);
    }

    /// <summary>
    /// Applies an already-parsed <c>--max-memory</c> value over this registry — the same FS-12 §5
    /// precedence level as <see cref="WithMaxMemoryFlag(string?)"/>, for the host that arrives
    /// with a number rather than with argv (FS-14's <c>MaxMemoryMegabytes</c>).
    /// </summary>
    /// <param name="megabytes">
    /// The cap in megabytes, or <see langword="null"/> when the caller set no cap.
    /// </param>
    /// <returns>
    /// This registry with the cap applied, or this registry unchanged when
    /// <paramref name="megabytes"/> is <see langword="null"/>.
    /// </returns>
    /// <exception cref="LimitOverrideException">
    /// <paramref name="megabytes"/> is not strictly positive, or is larger than
    /// <see cref="MaxMemoryMegabytes"/>.
    /// </exception>
    /// <remarks>
    /// A zero or negative value is the same usage error the text route raises, not an argument
    /// error and not a silent "no cap": FS-12 §5 says an override is strictly greater than zero
    /// and that values are never partially honoured, so the two routes have to reach one verdict.
    /// </remarks>
    public ResourceLimits WithMaxMemoryMegabytes(long? megabytes)
    {
        if (megabytes is not long value)
        {
            return this;
        }

        if (value <= 0)
        {
            throw LimitOverrideException.Unparseable(
                MaxMemoryFlag,
                value.ToString(CultureInfo.InvariantCulture));
        }

        if (value > MaxMemoryMegabytes)
        {
            throw LimitOverrideException.OutOfRange(
                MaxMemoryFlag,
                value.ToString(CultureInfo.InvariantCulture),
                MaxMemoryMegabytes);
        }

        return this with { MaxMemoryBytes = value * BytesPerMegabyte };
    }

    /// <summary>
    /// The <c>--timeout</c> flag, spelled as FS-10 §2 spells it. Same reason
    /// <see cref="MaxMemoryFlag"/> is a constant: the parser's row, a usage error's text and this
    /// resolver name one string.
    /// </summary>
    public const string TimeoutFlag = "--timeout";

    /// <summary>
    /// Applies the <c>--timeout</c> flag over this registry — the strongest of FS-12 §5's three
    /// precedence levels, so a host calls this on what
    /// <see cref="FromEnvironment(Func{string, string?})"/> returned and gets
    /// "flag &gt; environment &gt; default" by construction, exactly as
    /// <see cref="WithMaxMemoryFlag(string?)"/> does for the other row FS-10 §2 gives a flag.
    /// </summary>
    /// <param name="seconds">
    /// The flag's argument exactly as the command line carried it, or <see langword="null"/> when
    /// the flag was not passed. Read by FS-12 §5's rule: ASCII digits only, invariant culture,
    /// strictly positive, no sign, no separators, no radix prefix.
    /// </param>
    /// <returns>
    /// This registry with the flag applied, or this registry unchanged when the flag was absent.
    /// </returns>
    /// <exception cref="LimitOverrideException">
    /// The argument is not a positive whole number of seconds, or is larger than
    /// <see cref="MaxTimeoutSeconds"/>. FS-12 §5 makes that a usage error, exit 3.
    /// </exception>
    /// <remarks>
    /// The empty string is a usage error here where it means "unset" for <c>RENDLIO_TIMEOUT</c>,
    /// for the reason <see cref="WithMaxMemoryFlag(string?)"/> sets out at length: §5's carve-out
    /// is about a variable a host clears, and argv distinguishes a flag that was not passed from
    /// one passed with nothing after it.
    /// </remarks>
    public ResourceLimits WithTimeoutFlag(string? seconds)
    {
        if (seconds is null)
        {
            return this;
        }

        if (!long.TryParse(seconds, NumberStyles.None, CultureInfo.InvariantCulture, out long value)
            || value <= 0)
        {
            throw LimitOverrideException.Unparseable(TimeoutFlag, seconds);
        }

        // The same ceiling the environment route enforces, and for the same reason: above it the
        // value is not a longer deadline but a watchdog that cannot be constructed. Enforced here
        // rather than left to TimeSpan.FromSeconds so both routes reach one verdict.
        if (value > MaxTimeoutSeconds)
        {
            throw LimitOverrideException.OutOfRange(
                TimeoutFlag,
                value.ToString(CultureInfo.InvariantCulture),
                MaxTimeoutSeconds);
        }

        return this with { Timeout = TimeSpan.FromSeconds(value) };
    }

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
        LimitKind.Pages => MaxPages,
        LimitKind.GridEntries => MaxGridEntries,
        LimitKind.EditedPixels => MaxEditedPixels,
        LimitKind.PageContent => MaxPageContentBytes,
        LimitKind.Timeout => (long)Timeout.TotalSeconds,
        LimitKind.Memory => MaxMemoryBytes ?? 0L,
        LimitKind.CfRulesPerSheet => MaxCfRulesPerSheet,
        LimitKind.CfStatsDomainCells => MaxCfStatsDomainCells,
        LimitKind.CfEvaluations => MaxCfEvaluations,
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
