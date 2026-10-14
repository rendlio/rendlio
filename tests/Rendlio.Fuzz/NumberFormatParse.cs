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
/// under W2109 — so the declared-refusal set for this target is the staged-path set below and
/// nothing else, and a seed's hostility is read off <see cref="CompiledFormat.Diagnostics"/> rather
/// than off an exception type.</para>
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
    /// The staged-path marker FS-02's engine throws for a section kind or value kind whose renderer
    /// has not landed yet, spelled by <c>NumberFormatEngine.Staged</c>.
    /// </summary>
    /// <remarks>
    /// Matched on the message rather than on the type alone, because
    /// <see cref="NotImplementedException"/> from anywhere else in the module would be a finding and
    /// tolerating the bare type would swallow it. When the FS-02 front closes and the last
    /// <c>Staged</c> throw goes, this predicate stops matching anything and the target's declared
    /// set becomes empty — the end state FS-02 §5's "never an exception" contract describes. If the
    /// wording moves before then, every iteration reports a crash: loud, and the safe direction.
    /// <c>NumberFormatParserTargetTests</c> pins the anchor against the engine's own throw so the
    /// move is caught on the PR instead.
    /// </remarks>
    private const string StagedMarker = " is not implemented yet: FS-02 §";

    /// <summary>
    /// Whether an exception is one of FS-02's staged-path throws — the only refusal this target
    /// declares (FS-12 §1.4).
    /// </summary>
    /// <remarks>
    /// Used twice, and deliberately: <see cref="FuzzTargets"/> hands it to the target as its
    /// declared set, which is where <see cref="FuzzTarget"/>'s remarks say a target states one, and
    /// <see cref="Exercise"/> applies it per battery value so one staged kind does not end the
    /// iteration for the rest. One predicate, so the review decision is in one place.
    /// </remarks>
    /// <param name="ex">The exception the engine raised.</param>
    /// <returns>Whether the FS declares it.</returns>
    internal static bool IsStagedFormatPath(Exception ex) =>
        ex is NotImplementedException && ex.Message.Contains(StagedMarker, StringComparison.Ordinal);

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

        // FS-01 §4.3's five value kinds. §8, §9, §10 and §10.5 were the last staged section kinds
        // and have all landed, so `Staged` is no longer reachable and nothing the engine raises
        // carries StagedMarker any more. The filter below is a tolerance, not a live path; it
        // stays per battery value so a staged kind's return would cost one value rather than the
        // whole iteration. Nor is it covering for anything it excludes: the one throw that WAS
        // reachable — a second text section reaching the dispatch fallback, because only the FIRST
        // left §6's positional list — was `main`'s RE-309 and is fixed. The battery below holds no
        // negative and no zero, so the shape that escaped on ITS values was the conditional one:
        // `[<0]0;@;@` on 1234.5 took §6 step 1.3's first later unconditional section, which was the
        // second `@`, and left as an undeclared InvalidOperationException — a nightly crash waiting
        // on a corpus seed of that shape. It now hashes at step 1.4. (`0;@;@` never escaped here:
        // at a positive even the old reading rendered it, which is why the seed shape that mattered
        // carries a condition.) Retiring the tolerance and its unit row together is the front's
        // closing work item's, which NumberFormatEngine's own remarks name.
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
            try
            {
                FormatResult result = engine.Format(value, program);
                Observe(result.Segments);
                Observe(result.Diagnostics);
            }
            catch (Exception ex) when (IsStagedFormatPath(ex))
            {
            }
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
    /// drains every part and <c>GuardedXmlPart</c> reads every value, and there the reads have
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
