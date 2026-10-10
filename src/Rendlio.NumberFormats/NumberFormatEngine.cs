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
/// plus the rendering of literal-only sections (§7 step 11), of plain numeric ones (§7 steps 1–10,
/// <see cref="NumberSectionRenderer"/>), of §11's <c>General</c> — which is also the program §5
/// step 6 substitutes for a rejected code — and of §10's date sections. Each remaining
/// <see cref="SectionKind"/> and value kind throws <see cref="NotImplementedException"/> naming the
/// FS-02 section that owns it, so a path that is not built yet fails loudly at the one place it is
/// missing instead of silently producing an empty cell. This staging is deliberate and pre-approved:
/// no production call site exists until FS-03 wires the engine, the tests here exercise only the
/// implemented kinds, and the front's closing work item audits that none of these throws
/// remain.</para>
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

        if (!double.IsFinite(value.Number))
        {
            // Not defensive scaffolding: §11's decimal15 has no expansion of NaN or ±∞, and neither
            // will §7–§10's. FS-01 §4.3 already guarantees a finite Number — a `<v>` that parses to
            // ±∞ takes that section's Text(raw) + W1019 path instead — so the guard belongs once, at
            // this module's boundary, rather than five times inside the renderers.
            throw new ArgumentOutOfRangeException(
                nameof(value),
                value.Number,
                "A Number value must be finite: FS-01 §4.3 rejects a non-finite cached value before "
                + "it reaches this module, and FS-02 §7's decimal15 is defined for finite values only.");
        }

        FormatSection section = SingleNumericSection(format);
        if (section.Kind == SectionKind.Date)
        {
            return DateRenderer.Render(value.Number, section, format.Date1904);
        }

        IReadOnlyList<OutSegment> segments = section.Kind switch
        {
            SectionKind.LiteralOnly or SectionKind.General => Segments(section, value),
            SectionKind.Number => NumberSectionRenderer.Render(value.Number, section),
            _ => throw Staged(
                FormattableString.Invariant($"Rendering a {section.Kind} section"),
                Owner(section.Kind)),
        };

        return new FormatResult(
            segments,
            section.Color,
            // §2's biconditional: a number is class Date exactly when the applied section is a date
            // or elapsed section, so no kind rendered here leaves it anything but a Number — and §1
            // makes every Number rendering hash-eligible, literals included (§17 rule 1). For
            // General that is also what §11's closing note relies on: the full-width string here,
            // then §17's hash rule downstream if the column cannot hold it.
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
    /// The two section kinds whose output is a walk of the token stream, with no digit placeholders
    /// to assign to: §7 step 11's literal-only section, which shows no value at all, and §11's
    /// <c>General</c>, whose one token renders the whole value at its position (§4's
    /// <c>General</c> row).
    /// </summary>
    /// <remarks>
    /// Adjacent glyph runs are coalesced so the segment list is already in §18's canonical form —
    /// the General string coalesces with the literals around it like any other run, so
    /// <c>"["General"]"</c> is one segment. Fills and skips break a run because layout resolves them
    /// by width (§17).
    /// </remarks>
    private static List<OutSegment> Segments(FormatSection section, in CellValue value)
    {
        var writer = new OutSegmentWriter();
        string? general = null;

        foreach (FormatToken token in section.Tokens)
        {
            switch (token)
            {
                case LiteralToken literal:
                    writer.Append(literal.Text);
                    break;

                case GeneralToken:
                    // §4 gives `General` a position, and §12 rule 2's reading of a repeated `@` is
                    // the same one here: a second occurrence emits the value again. Rendered once
                    // per section because §11 is a pure function of the value and the culture.
                    writer.Append(general ??= GeneralString.Render(value.Number, section.Culture));
                    break;

                case DecimalPointToken:
                    writer.Append(section.Culture.DecimalSep);
                    break;

                case PercentToken:
                    // §4: a `%` emits the literal at its position. Its ×100 has nothing to scale
                    // here, because a literal-only section shows no value at all — and a General
                    // section carrying one is rejected at compile time (§5 step 6).
                    writer.Append('%');
                    break;

                case FillToken fill:
                    writer.Break(new OutFill(fill.Ch));
                    break;

                case SkipToken skip:
                    writer.Break(new OutSkip(skip.Ch));
                    break;

                default:
                    throw new InvalidOperationException(
                        $"A {section.Kind} section cannot carry a {token.GetType().Name}; "
                        + "FS-02 §5 step 3 classifies any value-rendering token into another kind, "
                        + "and step 6 rejects a General section mixed with one.");
            }
        }

        return writer.Complete();
    }

    private static string Owner(SectionKind kind) => kind switch
    {
        SectionKind.Scientific => "§8",
        SectionKind.Fraction => "§9",
        SectionKind.Date => "§10",
        SectionKind.Elapsed => "§10.5",
        SectionKind.Text => "§12",
        SectionKind.General => "§11",

        // LiteralOnly (§7 step 11), Number (§7 steps 1–10) and General (§11) all render, so none of
        // the three reaches here.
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
