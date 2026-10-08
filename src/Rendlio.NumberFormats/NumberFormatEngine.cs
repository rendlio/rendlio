using System.Text;

namespace Rendlio.NumberFormats;

/// <summary>
/// The FS-02 format engine. One instance per conversion: the §5 compile memo lives on the instance
/// because the palette it resolved <c>[ColorN]</c> against is workbook-constant.
/// </summary>
/// <remarks>
/// <para>Thread-safe and free of ambient state. <see cref="Compile"/> is a memoised pure function
/// and <see cref="Format"/> reads only its arguments, so layout may call one instance from every
/// render thread.</para>
/// <para><b>Value rendering lands across the FS-02 front, and the unimplemented kinds throw.</b>
/// This engine implements compilation in full — every section kind, every compile-time diagnostic —
/// plus the rendering of literal-only sections. Each remaining <see cref="SectionKind"/> and value
/// kind throws <see cref="NotImplementedException"/> naming the FS-02 section that owns it, so a
/// path that is not built yet fails loudly at the one place it is missing instead of silently
/// producing an empty cell. This staging is deliberate and pre-approved: no
/// production call site exists until FS-03 wires the engine, the tests here exercise only the
/// implemented kinds, and the front's closing work item audits that none of these throws remain.</para>
/// </remarks>
public sealed class NumberFormatEngine : INumberFormatEngine
{
    private readonly CompiledFormatCache _cache;

    /// <summary>Creates an engine with FS-02 §5's cache capacity.</summary>
    public NumberFormatEngine()
        : this(NumberFormatLimits.CompiledFormatCacheCapacity)
    {
    }

    /// <summary>Creates an engine with a given memo capacity, for the cache's own tests.</summary>
    /// <param name="cacheCapacity">The entry cap.</param>
    internal NumberFormatEngine(int cacheCapacity)
    {
        _cache = new CompiledFormatCache(cacheCapacity);
    }

    /// <summary>How many programs the memo holds — the §5 capacity's observable side.</summary>
    internal int CacheCount => _cache.Count;

    /// <inheritdoc/>
    public CompiledFormat Compile(
        string formatCode,
        CultureSpec culture,
        bool date1904,
        IReadOnlyList<uint> palette)
    {
        ArgumentNullException.ThrowIfNull(formatCode);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(palette);
        if (palette.Count != NumberFormatLimits.LegacyPaletteSize)
        {
            throw new ArgumentException(
                FormattableString.Invariant(
                    $"FS-02 §1 takes the resolved 56-entry legacy palette; got {palette.Count} entries."),
                nameof(palette));
        }

        var key = new CompiledFormatKey(formatCode, culture.Bcp47, date1904);
        return _cache.TryGet(key, out CompiledFormat cached)
            ? cached
            : _cache.Add(key, NumberFormatCompiler.Compile(formatCode, culture, date1904, palette));
    }

    /// <inheritdoc/>
    public FormatResult Format(in CellValue value, CompiledFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);

        if (value.Kind != CellValueKind.Number)
        {
            throw Staged(
                FormattableString.Invariant($"Formatting a {value.Kind} value"),
                value.Kind == CellValueKind.Text ? "§12" : "§13");
        }

        FormatSection section = SingleNumericSection(format);
        if (section.Kind != SectionKind.LiteralOnly)
        {
            throw Staged(
                FormattableString.Invariant($"Rendering a {section.Kind} section"),
                Owner(section.Kind));
        }

        return new FormatResult(
            LiteralSegments(section),
            section.Color,
            // §2's biconditional: a number is class Date exactly when the applied section is a date
            // or elapsed section, so a literal-only section leaves it a Number — and §1 makes every
            // Number rendering hash-eligible, literals included (§17 rule 1).
            ValueClass.Number,
            NumericHashEligible: true,
            Diagnostics: []);
    }

    /// <summary>
    /// §6's selection, for the one shape this child implements: a program with exactly one
    /// unconditional numeric section, which §6 step 2.1 applies to the value as it stands.
    /// </summary>
    private static FormatSection SingleNumericSection(CompiledFormat format)
    {
        FormatSection? only = null;
        for (int index = 0; index < format.Sections.Length; index++)
        {
            if (index == format.TextSectionIndex)
            {
                continue;
            }

            if (only is not null)
            {
                throw Staged("Selecting among several sections", "§6");
            }

            only = format.Sections[index];
        }

        if (only is null || format.HasConditions)
        {
            throw Staged(
                only is null ? "Routing a number through a text-only format" : "Conditional section selection",
                only is null ? "§12" : "§6");
        }

        return only;
    }

    /// <summary>
    /// §7 step 11: a section with no digit placeholders emits only its literals — the value is not
    /// shown. Adjacent literal runs are coalesced so the segment list is already in §18's canonical
    /// form, and fills and skips break a run because layout resolves them by width (§17).
    /// </summary>
    private static List<OutSegment> LiteralSegments(FormatSection section)
    {
        var segments = new List<OutSegment>();
        var text = new StringBuilder();

        void Flush()
        {
            if (text.Length > 0)
            {
                segments.Add(new OutText(text.ToString()));
                text.Clear();
            }
        }

        foreach (FormatToken token in section.Tokens)
        {
            switch (token)
            {
                case LiteralToken literal:
                    text.Append(literal.Text);
                    break;

                case DecimalPointToken:
                    text.Append(section.Culture.DecimalSep);
                    break;

                case PercentToken:
                    // §4: a `%` emits the literal at its position. Its ×100 has nothing to scale
                    // here, because a literal-only section shows no value at all.
                    text.Append('%');
                    break;

                case FillToken fill:
                    Flush();
                    segments.Add(new OutFill(fill.Ch));
                    break;

                case SkipToken skip:
                    Flush();
                    segments.Add(new OutSkip(skip.Ch));
                    break;

                default:
                    throw new InvalidOperationException(
                        $"A {SectionKind.LiteralOnly} section cannot carry a {token.GetType().Name}; "
                        + "FS-02 §5 step 3 classifies any value-rendering token into another kind.");
            }
        }

        Flush();
        return segments;
    }

    private static string Owner(SectionKind kind) => kind switch
    {
        SectionKind.Number => "§7",
        SectionKind.Scientific => "§8",
        SectionKind.Fraction => "§9",
        SectionKind.Date => "§10",
        SectionKind.Elapsed => "§10.5",
        SectionKind.Text => "§12",
        SectionKind.General => "§11",
        _ => "§7",
    };

    /// <summary>
    /// The staged-path throw. The message names the FS-02 section that owns the missing work, which
    /// is what the front's closing audit greps for — a work-item id would not survive in the source.
    /// </summary>
    /// <remarks>
    /// It deliberately names no <c>F-NUM-*</c> id: FS-02 §1 consequence 1 keeps feature ids out of
    /// this module altogether, and a module-local table mapping section kinds to id strings is
    /// exactly the indirection RENDLIO003 exists to refuse.
    /// </remarks>
    private static NotImplementedException Staged(string what, string section) =>
        new($"{what} is not implemented yet: FS-02 {section} lands it.");
}
