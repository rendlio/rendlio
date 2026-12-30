using Rendlio.NumberFormats;

// Aliased rather than imported wholesale: FS-00 §4 makes Rendlio.NumberFormats a leaf that cannot
// name Rendlio.Model's types, so both assemblies spell a `CellValue` of their own and importing the
// two namespaces together is ambiguous. The palette is the only thing this file wants from the
// model side, and FS-02 §1 takes it as bare uint anyway.
using IndexedPalette = Rendlio.Model.IndexedPalette;

namespace Rendlio.Fuzz;

/// <summary>
/// The body of the <c>NumberFormatParser</c> target — FS-12 §14.1's <c>fuzz-numfmt</c> row, the one
/// row whose Input column reads "Format code strings" rather than part bytes. Decodes the input as
/// UTF-16 code units and drives FS-02's <see cref="INumberFormatEngine.Compile"/> and
/// <see cref="INumberFormatEngine.Format"/> over a fixed five-value battery.
/// </summary>
/// <remarks>
/// <para><strong>There is no guard in front of this one, and that is the point.</strong> The six
/// part-bytes targets fuzz FS-12 §4's hardened reader because the parsers behind it do not exist;
/// here the module itself is the thing under test, and it answers hostile input by returning rather
/// than by throwing. FS-02 §5 step 6 records a W2101 <see cref="FormatDiagnostic"/> and substitutes
/// the compiled General program on any grammar violation, and §4's 255-unit limit is the same shape
/// under W2109 — so this target's declared-refusal set is **empty**, and a seed's hostility is read
/// off <see cref="CompiledFormat.Diagnostics"/> rather than off an exception type. It held one
/// entry while FS-02's renderers were landing one section kind at a time: a
/// <see cref="NotImplementedException"/> whose message carried the engine's staged-path marker. The
/// front's closing work item retired the last of those throws and this tolerance with them, which
/// is the end state FS-02 §5's "never an exception" contract describes — every exception out of
/// <c>Compile</c> or <c>Format</c> is now a finding, with nothing in front of it.</para>
/// <para><strong>The byte → string decode is part of the target.</strong> AFL delivers bytes;
/// FS-02 takes a <see cref="string"/>, which in .NET is a sequence of UTF-16 code units with no
/// well-formedness guarantee. <see cref="Decode"/> is therefore a reinterpretation rather than a
/// transcoding — see its own remarks — because a decoder that replaced ill-formed sequences would
/// put lone surrogates permanently out of the fuzzer's reach, and a lone surrogate in a format code
/// is input, not a crash.</para>
/// <para><strong>What this target does not reach.</strong> FS-02 §5's 10 000-entry memo bound: one
/// iteration compiles one code, so eviction is two orders of magnitude away and a shared engine
/// would buy it at the price of AFL's stability metric (identical input, different coverage on the
/// second execution). The bound is pinned by <c>CompiledFormatCacheTests</c> and
/// <c>CacheDeterminismFixtureTests</c> in <c>tests/Rendlio.NumberFormats.Tests</c> instead; what
/// runs here is the memo's insertion path, once per iteration.</para>
/// </remarks>
internal static class NumberFormatParse
{
    /// <summary>
    /// Reinterprets the input bytes as UTF-16 code units, little-endian.
    /// </summary>
    /// <remarks>
    /// <para>Total by construction, which is what FS-12 §14.1's "Format code strings" input needs:
    /// every byte pair is a <see cref="char"/>, ill-formed sequences included, so AFL can put a lone
    /// surrogate — or an unpaired low surrogate, or a reversed pair — into a format code and see
    /// what the §4 tokenizer does with it. <see cref="System.Text.Encoding.Unicode"/> cannot be used
    /// for this: its default fallback rewrites an unpaired surrogate to U+FFFD, so the whole class
    /// of ill-formed input would be unreachable, silently.</para>
    /// <para>An odd trailing byte is zero-extended into a final code unit rather than dropped, so
    /// every byte of the input influences the output. Dropping it would make AFL's one-byte
    /// append at an odd length a no-op — a dead mutation the fuzzer would keep re-trying.</para>
    /// <para>The result is not truncated. A megabyte of input decodes to half a megabyte of
    /// <see cref="char"/> and is then rejected by FS-02 §4's 255-unit limit on a single length read,
    /// before tokenizing — so the oversized path costs one allocation and no parse work.</para>
    /// </remarks>
    /// <param name="bytes">The input bytes.</param>
    /// <returns>The format code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bytes"/> is null.</exception>
    internal static string Decode(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        return bytes.Length == 0
            ? string.Empty
            : string.Create(
                (bytes.Length + 1) / 2,
                bytes,
                static (chars, source) =>
                {
                    for (int index = 0; index < chars.Length; index++)
                    {
                        int low = source[index * 2];
                        int high = (index * 2) + 1 < source.Length ? source[(index * 2) + 1] : 0;
                        chars[index] = (char)(low | (high << 8));
                    }
                });
    }

    /// <summary>Compiles one candidate format code and formats the battery through it.</summary>
    /// <param name="input">The input bytes, seekable and rewound.</param>
    /// <remarks>
    /// <para>The FS-12 §5 registry is deliberately not a parameter. FS-02 §4's hostile limits
    /// paragraph rules that neither of this module's two limits takes a <c>RENDLIO_MAX_*</c>
    /// override — raising the 255-unit cap on one machine would render the same workbook differently
    /// there (FS-00 §3 R4), and the memo capacity is output-neutral — so there is no
    /// <c>ResourceLimits</c> field to honour and nothing in <c>Rendlio.NumberFormats</c> reads the
    /// environment.</para>
    /// <para>Everything the engine touches is constructed inside this method, the engine and the
    /// battery included. That is the rule in <c>Program.cs</c>'s remarks, not a style choice: under
    /// an instrumented build any engine code running before <c>Fuzzer.Run</c> aims the coverage
    /// pointer dereferences null, and a static field initialiser on this class would run wherever
    /// the runtime chose to initialise the type — which for the registry's delegate is outside the
    /// callback.</para>
    /// </remarks>
    internal static void Exercise(Stream input)
    {
        string formatCode = Decode(ReadAll(input));

        // FS-01 §6.7.1's default 56-entry legacy palette — the list a workbook with no
        // `indexedColors` override hands across the FS-02 §1 seam, so `[ColorN]` resolves against
        // what production would resolve against rather than against a palette invented here.
        IReadOnlyList<uint> palette = IndexedPalette.Default.LegacyValues;

        // A fresh engine per iteration, for the reason ContainerWalk gives for its governor and one
        // of its own: AFL calibrates an input by executing it several times and treats an edge that
        // differs between those executions as unstable, so a memo carried across iterations would
        // make the first execution of every input compile and the rest hit the cache. The engine
        // holds nothing else, so this costs one allocation.
        var engine = new NumberFormatEngine();
        CompiledFormat program = engine.Compile(formatCode, CultureSpec.EnUs, date1904: false, palette);
        Observe(program.Diagnostics);

        // FS-01 §4.3's five value kinds, formatted with nothing caught around them. §8, §9, §10 and
        // §10.5 were the last staged section kinds; all of them landed, the engine's staged throw
        // went with the front's closing work item, and the tolerance that used to wrap this loop
        // went with it. Nothing is lost by removing it: the one throw that WAS ever reachable here
        // — a second text section reaching the dispatch fallback, because only the FIRST left §6's
        // positional list — was `main`'s RE-309, and it escaped as an InvalidOperationException the
        // tolerance never covered anyway. The battery below holds no negative and no zero, so the
        // shape that escaped on ITS values was the conditional one: `[<0]0;@;@` on 1234.5 took §6
        // step 1.3's first later unconditional section, which was the second `@` — a nightly crash
        // waiting on a corpus seed of that shape. It now hashes at step 1.4. (`0;@;@` never escaped
        // here: at a positive even the old reading rendered it, which is why the seed shape that
        // mattered carries a condition.)
        CellValue[] battery =
        [
            CellValue.ForNumber(1234.5),
            CellValue.ForText("text"),
            CellValue.ForBoolean(true),
            CellValue.ForError(ExcelError.Div0),
            CellValue.Blank,
        ];

        foreach (CellValue value in battery)
        {
            FormatResult result = engine.Format(value, program);
            Observe(result.Segments);
            Observe(result.Diagnostics);
        }
    }

    /// <summary>Reads the whole input into memory.</summary>
    /// <param name="input">The buffered, rewound input <c>FuzzTarget</c> hands over.</param>
    /// <returns>The bytes.</returns>
    private static byte[] ReadAll(Stream input)
    {
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>Reads the returned list — its <c>Count</c> and every element.</summary>
    /// <remarks>
    /// <para>Deliberately not claimed to force anything <em>today</em>. FS-02 returns
    /// <see cref="CompiledFormat.Diagnostics"/>, <see cref="FormatResult.Diagnostics"/> and
    /// <see cref="FormatResult.Segments"/> already materialised — <see cref="IReadOnlyList{T}"/>
    /// over a <see cref="List{T}"/> or an array — so the element read is side-effect-free and the
    /// JIT is free to delete the whole loop once the indexer inlines. Nothing is lost when it does:
    /// there is no laziness here to force. What the call site keeps is the property read itself,
    /// which is where a future lazily-built member would put its work, and an indexer that
    /// materialised on demand would not be eliminable — so the loop earns its keep only if that
    /// day comes. Treat it as the harness's convention, not as a guarantee: <c>ContainerWalk</c>
    /// drains every part and <c>WorkbookRead</c> hands every part to its reader, and there the reads have
    /// teeth (<c>XmlReader.Value</c> genuinely builds the text it returns).</para>
    /// <para>Only the two lists are walked. <see cref="CompiledFormat.Sections"/> and
    /// <see cref="FormatResult"/>'s <c>ColorOverride</c>, <c>Class</c> and <c>NumericHashEligible</c>
    /// are read by nobody here — they are eager scalars and an array on eager records, so reading
    /// them would add the same dead load and no coverage. What they hold per input is pinned by
    /// assertion instead, in <c>tests/Rendlio.NumberFormats.Tests</c>, which is where a wrong value
    /// is a finding rather than a crash.</para>
    /// </remarks>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="items">The list to walk.</param>
    private static void Observe<T>(IReadOnlyList<T> items)
    {
        for (int index = 0; index < items.Count; index++)
        {
            _ = items[index];
        }
    }
}
