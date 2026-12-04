using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.Recalc.Tests;

/// <summary>
/// The symbols <c>native/rendlio-recalc-shim</c> actually exports, held to the sketch FS-11 §5.2
/// declares them from.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Fs11FormattingAbiContractTests"/> reads the entry point out of FS-11 and out of
/// ADR-019 and requires the two documents to name the same symbol. Both are Markdown. Nothing
/// reads the <em>crate</em>, and that gap is not hypothetical: this branch carried a shim
/// exporting <c>rendlio_recalc_v1_prepare_expression</c> and <c>…_evaluate_expressions</c> —
/// neither of them in the sketch — and exporting no <c>…_evaluate_formatting</c> at all, through a
/// whole-solution green run. A managed caller written against the FS would have failed to bind
/// every symbol it looked for, and the first gate able to say so was a person reading the diff.
/// </para>
/// <para>
/// Text rather than symbols out of a built library, deliberately. Reading the real export table
/// would mean a Rust toolchain behind <c>dotnet test rendlio.sln</c>, which is the thing the
/// fourth lane exists to avoid (CONTRIBUTING.md, "the native lane is a FOURTH lane"): every change in
/// the tree would then pay for a container build whatever it touched. The crate's sources are
/// committed text, and an <c>extern "C"</c> declaration is as reliable a statement of what is
/// exported as anything short of the linker — <c>cargo build</c> is what proves it links, and the
/// lane that runs it also runs <c>nm</c> over the result.
/// </para>
/// </remarks>
public sealed partial class ShimExportCensusTests
{
    /// <summary>The crate's one translation unit holding the C ABI.</summary>
    private const string ShimSource = "native/rendlio-recalc-shim/src/lib.rs";

    /// <summary>The managed side's one translation unit holding the imports (FS-11 §4/§5).</summary>
    private const string Adapter = "src/Rendlio.Recalc/ShimAbi.cs";

    /// <summary>
    /// The project FS-12 §13's allowlist admits to declaring them — <c>Rendlio.Text</c> is the
    /// only other, and it is another module's.
    /// </summary>
    private const string AdapterProject = "src/Rendlio.Recalc";

    /// <summary>The module whose §5.2 sketch is normative for the ABI.</summary>
    private const string Fs11 = "docs/FS/FS-11-recalculation.md";

    /// <summary>
    /// The no-mangle attribute, in both spellings — the 2024 edition moved it inside
    /// <c>unsafe(…)</c>.
    /// <para>
    /// ONE constant, shared by <see cref="Export"/> and <see cref="NoMangle"/>, and that is the
    /// point of it rather than economy. <see cref="ExportBody"/> CLOSES a body on the attribute
    /// <see cref="Export"/> OPENS one on, so the two patterns are a single fact stated twice: a
    /// crate that took the newer spelling while only one of them read it would keep the export
    /// census working exactly as its remark promises and leave the body reader returning
    /// everything from the function to the end of the file — with the ordering guard below then
    /// measuring `ensure_builtins_loaded` ANYWHERE LATER IN THE CRATE rather than inside the one
    /// export it is about. Concatenated into each pattern rather than duplicated into both.
    /// </para>
    /// </summary>
    private const string NoMangleAttribute = @"\#\[(?:unsafe\()?no_mangle\)?\]";

    /// <summary>The FS-11 section carrying the shim, the ABI sketch, packaging and isolation.</summary>
    private const string NativeIntegration = "## 5. Native engine integration";

    /// <summary>
    /// Sketched exports that belong to a later scope and are deliberately not built yet.
    /// <para>
    /// FS-11 §5.2 says so in terms, listing the prototype's eight and then: "of the four this
    /// sketch has beyond them only <c>engine_info</c> is read in the default mode — <c>parse</c>,
    /// <c>dependencies</c> and <c>evaluate</c> are strict-v1's". This scope is formatting
    /// evaluation (FS-11 §2.7), so the three are out of it by the FS's own division of the work.
    /// </para>
    /// <para>
    /// Held here as a list rather than parsed out of that sentence because the sentence is prose
    /// and would make the gate hostage to its wording. What keeps the list honest is the set
    /// equality below: it is checked against two independent documents at once, so a name can only
    /// sit here while the FS sketches it AND the crate does not export it. A fourth entry appearing
    /// means somebody deferred an export, which is a decision to argue rather than a line to add.
    /// </para>
    /// </summary>
    private static readonly string[] DeferredToStrictV1 =
    [
        "rendlio_recalc_v1_parse",
        "rendlio_recalc_v1_dependencies",
        "rendlio_recalc_v1_evaluate",
    ];

    [Fact]
    public void The_crate_exports_exactly_the_sketch_minus_what_is_deferred()
    {
        string[] exported = ExportedSymbols();
        string[] sketched = SketchedSymbols();

        // Read before anything is compared against it. Both sides are regex parses over documents
        // that move, and a parser returning nothing would satisfy every set relation below.
        exported.Length.ShouldBeGreaterThan(
            5,
            $"{ShimSource} parsed to {exported.Length} exported symbols. The parser reads "
                + "`#[no_mangle]` + `extern \"C\"` declarations; a crate that spells them another "
                + "way needs the parser taught, not this assertion dropped.");

        sketched.Length.ShouldBeGreaterThan(
            5,
            $"{Fs11} §5.2's fenced C block parsed to {sketched.Length} symbols.");

        foreach (string deferred in DeferredToStrictV1)
        {
            // `Contains(…).ShouldBeTrue(message)` rather than `ShouldContain` with a message: over
            // a string sequence that overload binds Shouldly's `Case` parameter and does not
            // compile, and this form makes the comparison ordinal explicitly.
            sketched.Contains(deferred, StringComparer.Ordinal).ShouldBeTrue(
                $"'{deferred}' is listed here as deferred to strict-v1 and {Fs11} §5.2 no longer "
                    + "sketches it. A deferral of something nobody asked for excuses nothing.");
        }

        string[] owed = [.. sketched.Except(DeferredToStrictV1, StringComparer.Ordinal).Order(StringComparer.Ordinal)];

        // `Case.Sensitive` is spelled rather than left to a default: over string sequences the
        // two-argument overload binds that parameter, so a message passed in its place does not
        // compile. Symbol names are case-sensitive to the linker, so this is also the right answer.
        exported.Order(StringComparer.Ordinal).ShouldBe(
            owed,
            Case.Sensitive,
            "the shim's exports and FS-11 §5.2's sketch disagree.\n"
                + $"  exported by {ShimSource}: {string.Join(", ", exported.Order(StringComparer.Ordinal))}\n"
                + $"  owed by the sketch:       {string.Join(", ", owed)}\n"
                + "An export the sketch does not name is an ABI no managed caller can be written "
                + "against; a sketched symbol the crate does not export is a call that binds to "
                + "nothing at load time. If a symbol is genuinely a later scope's, add it to "
                + "DeferredToStrictV1 with the argument — do not widen this assertion.");
    }

    [Fact]
    public void The_formatting_scope_is_reached_through_one_entry_point()
    {
        // The narrow, load-bearing half of the census above, asserted on its own so a failure says
        // which rule broke. FS-11 §5.2: "`rendlio_recalc_v1_evaluate_formatting` is the formatting
        // scope's one entry point, and §4's two `*Expression(s)` members are its interior rather
        // than exports of their own." The prepare/evaluate split stays real — as private functions
        // selected by whether the request's cell list is empty — and that is exactly what must not
        // reach the ABI.
        string[] exported = ExportedSymbols();

        exported.Contains("rendlio_recalc_v1_evaluate_formatting", StringComparer.Ordinal).ShouldBeTrue(
            "the shim exports no `…_evaluate_formatting`. ADR-019 §OPEN-E decided it and FS-11 §4 "
                + "rule 6 maps both managed members onto it, so a crate without it is a crate the "
                + "managed adapter cannot bind to.");

        exported.Contains("rendlio_recalc_v1_engine_info", StringComparer.Ordinal).ShouldBeTrue(
            "the shim exports no `…_engine_info`. FS-11 §2.7 (g) needs the engine's identity to "
                + "survive a workbook that never loaded — it is what separates case 1 "
                + "(`EngineUnavailable`, nulls in the report) from case 2 (`EngineFault`, identity "
                + "reported, prepared: 0) — and there is no other export it can come from.");

        foreach (string interior in (string[])["prepare_expression", "evaluate_expressions"])
        {
            exported.Contains("rendlio_recalc_v1_" + interior, StringComparer.Ordinal).ShouldBeFalse(
                $"the shim exports `…_{interior}`. The prepare/evaluate split is the managed "
                    + "adapter's (FS-11 §4 rule 6) and the crate's own private interior; promoting "
                    + "it to the ABI is the shape ADR-019 §OPEN-E closed against.");
        }
    }

    /// <summary>
    /// FS-11 §5.2's registry rule, read off the crate's body rather than off its exports — the one
    /// property of this ABI that a correctly bound, correctly returning call can still get wrong.
    /// </summary>
    /// <remarks>
    /// <para><b>Measured, RE-1184.</b> <c>rendlio_recalc_v1_supported_functions</c> snapshotted a
    /// function table the chosen engine builds <em>lazily</em> and process-globally: nothing
    /// registers a function until an evaluating engine is constructed, which on this ABI happens
    /// inside <c>…_load_workbook</c>. The first call in a process therefore answered with an empty
    /// buffer and <c>OK</c>, FS-11 §4 has the adapter cache that for the life of the handle, and
    /// the native lane's superset assertion passed only because its siblings had loaded a workbook
    /// first. Nothing about the call is malformed, so no census of symbols or statuses reaches it.</para>
    /// <para><b>The behaviour is measured where it can be, which is not here.</b> The crate's
    /// <c>tests/cold_registry.rs</c> is a separate test binary and therefore a process in which
    /// nothing else has run — the only isolation cargo offers, and the only kind this property
    /// admits. That runs in the Rust lane (<c>tools/recalc-shim/build.ps1 -Check</c> and the
    /// <c>native-shim</c> CI job), which CONTRIBUTING.md scopes to changes that touch <c>native/</c>.
    /// This is the half that runs on the verdict every change in the tree already takes: text over
    /// committed text, no Rust toolchain and no library — the same argument
    /// <see cref="The_adapter_imports_exactly_the_symbols_the_crate_exports"/> makes for living
    /// here rather than in the fourth lane.</para>
    /// </remarks>
    [Fact]
    public void The_registry_export_builds_the_registry_before_it_snapshots()
    {
        string body = ExportBody("rendlio_recalc_v1_supported_functions");

        int snapshots = body.IndexOf("snapshot_registered", StringComparison.Ordinal);
        snapshots.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{ShimSource}'s `…_supported_functions` no longer reads the engine's registry through "
                + "`snapshot_registered`. If it enumerates it another way, teach this test the new "
                + "spelling — what it guards is the ORDER of two calls, and it cannot see one of "
                + "them.");

        int initialises = body.IndexOf("ensure_builtins_loaded", StringComparison.Ordinal);
        initialises.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{ShimSource}'s `…_supported_functions` snapshots the engine's registry without "
                + "initialising it first. The engine registers its functions when an evaluating "
                + "engine is constructed — `…_load_workbook` — so without this the FIRST call in a "
                + "process answers `OK` with an EMPTY buffer, and FS-11 §4 makes that the engine's "
                + "cached answer for the life of the handle. See the crate's tests/cold_registry.rs.");

        initialises.ShouldBeLessThan(
            snapshots,
            $"{ShimSource}'s `…_supported_functions` initialises the registry AFTER it snapshots "
                + "it, which is the same empty first answer with an extra call in it.");

        // The rule this implements, where an implementer of this ABI reads it rather than in a
        // comment they would have to go looking for.
        Section(Fs11, NativeIntegration)
            .Contains("initialises the registry before it snapshots", StringComparison.Ordinal)
            .ShouldBeTrue(
                $"{Fs11} §5.2 no longer states that the registry export initialises the registry "
                    + "before it snapshots. The crate does it; a shim written from the FS alone "
                    + "would not, and this is the document such a shim is written from.");
    }

    /// <summary>
    /// The third document in the same conversation: the managed side's <c>[LibraryImport]</c>
    /// declarations, held to the crate's exports in both directions.
    /// </summary>
    /// <remarks>
    /// <para><b>What it prevents has a name and a time of death.</b> A P/Invoke binds at the FIRST
    /// CALL, not at load, so an entry-point string that no longer matches an export is a
    /// <see cref="EntryPointNotFoundException"/> on a live conversion — which FS-11 §2.7 (g) case 1
    /// then reports as "engine unavailable" for the rest of the process's life. The adapter's own
    /// remarks say as much about the three strict-v1 symbols it deliberately does not declare
    /// ("declaring them would compile and then fail at the first call"), and nothing until now read
    /// the declarations it does make.</para>
    /// <para><b>And it is measured HERE rather than in the fourth lane on purpose.</b>
    /// <c>native/native.sln</c> would catch a broken binding by calling it — but that lane is
    /// outside <c>rendlio.sln</c> and CONTRIBUTING.md scopes it to the changes that touch the shim, so a
    /// rename inside <c>src/Rendlio.Recalc</c> or inside the crate would pass every gate its author
    /// is obliged to run. This is text over committed text: no Rust toolchain, no library, and it
    /// runs on the verdict every change in the tree already takes.</para>
    /// </remarks>
    [Fact]
    public void The_adapter_imports_exactly_the_symbols_the_crate_exports()
    {
        string[] exported = ExportedSymbols();
        string[] imported = ImportedEntryPoints();

        // Read before either set is compared, in this file's own idiom: a parse that returned
        // nothing would satisfy a subset relation and reduce the equality below to "both empty".
        imported.Length.ShouldBeGreaterThan(
            5,
            $"{Adapter} parsed to {imported.Length} `[LibraryImport]` entry points. The parser reads "
                + "`EntryPoint = \"…\"`; imports spelled another way need it taught rather than this "
                + "assertion dropped.");

        // Every import carries an explicit entry point, which is what makes the count above the
        // whole surface: a `[LibraryImport]` without one binds to the METHOD's name, which this
        // census cannot see and the linker would not find.
        Declaration().Count(AdapterSource()).ShouldBe(
            imported.Length,
            $"{Adapter} declares a `[LibraryImport]` with no `EntryPoint = \"…\"`. The generated stub "
                + "would then look for a symbol named after the managed method, which is not one the "
                + "crate exports — name it explicitly, as every other import here does.");

        foreach (string entryPoint in imported)
        {
            // `StartsWith(…).ShouldBeTrue(message)` for the reason the census above spells out: the
            // message overload binds Shouldly's `Case` parameter, and this form states the
            // comparison — a linker's — explicitly.
            entryPoint.StartsWith(
                "rendlio_recalc_v" + NativeRecalcEngine.SupportedAbiVersion.ToString(CultureInfo.InvariantCulture) + "_",
                StringComparison.Ordinal).ShouldBeTrue(
                $"{Adapter} imports '{entryPoint}' while NativeRecalcEngine.SupportedAbiVersion is "
                    + $"{NativeRecalcEngine.SupportedAbiVersion}. FS-11 §4: a new C ABI \"is a new set "
                    + "of `rendlio_recalc_v2_*` symbols and not a silent bump\", so the revision in "
                    + "the symbols and the one the adapter refuses a mismatch against are one fact.");
        }

        exported.Order(StringComparer.Ordinal).ShouldBe(
            imported.Order(StringComparer.Ordinal),
            Case.Sensitive,
            "the crate's exports and the managed adapter's imports disagree.\n"
                + $"  exported by {ShimSource}: {string.Join(", ", exported.Order(StringComparer.Ordinal))}\n"
                + $"  imported by {Adapter}:    {string.Join(", ", imported.Order(StringComparer.Ordinal))}\n"
                + "An import the crate does not export fails at its first call with "
                + "EntryPointNotFoundException, which FS-11 §2.7 (g) case 1 reports as a permanently "
                + "unavailable engine. An export nothing imports is an ABI surface no caller reaches "
                + "— if it is a later scope's, it belongs in FS-11 §5.2's sketch and in "
                + "DeferredToStrictV1 with the argument, which is where the three strict-v1 symbols "
                + "already sit.");

        // The census's own self-check: it reads ONE file, so a second file in the project declaring
        // an import would be a binding it never looked at. FS-12 §13 admits this project as a whole
        // to the interop allowlist, not this file, so nothing else stops the surface from spreading.
        foreach (string file in Directory.EnumerateFiles(
            Path.Combine(RepoPaths.Root, AdapterProject.Replace('/', Path.DirectorySeparatorChar)),
            "*.cs",
            SearchOption.AllDirectories))
        {
            if (string.Equals(Path.GetFileName(file), Path.GetFileName(Adapter), StringComparison.Ordinal))
            {
                continue;
            }

            // The declaration, not the word: every file in this project that explains the interop
            // names the attribute in prose, and `ShimLibrary`'s remarks name it twice.
            Declaration().IsMatch(File.ReadAllText(file)).ShouldBeFalse(
                $"'{Path.GetFileName(file)}' declares a P/Invoke and this census reads only "
                    + $"{Adapter}, so that declaration is bound by nothing. FS-11 §5.2's ABI is one "
                    + "surface; keep it in one file or teach this census to read the project.");
        }
    }

    /// <summary>Every symbol the crate declares with C linkage and no name mangling.</summary>
    /// <returns>The exported symbol names, in source order.</returns>
    private static string[] ExportedSymbols() =>
        [.. Export().Matches(Read(ShimSource)).Select(static match => match.Groups["name"].Value)];

    /// <summary>One export's declaration and body, closed by the next export's attribute.</summary>
    /// <param name="symbol">The exported symbol whose body to read.</param>
    /// <returns>
    /// The crate text from that function's signature to the next no-mangle attribute in either
    /// spelling (<see cref="NoMangleAttribute"/>), with every comment removed.
    /// </returns>
    /// <remarks>
    /// <para>Closed by the next attribute rather than by brace matching: the crate's exports are
    /// one after another with nothing between them but the section comments, and a brace counter
    /// would be a Rust parser in a census that exists precisely so this project needs no
    /// toolchain.</para>
    /// <para><b>The comments come out, and that is not tidiness.</b> MEASURED: with them left in,
    /// deleting the <c>ensure_builtins_loaded</c> CALL from the body left the caller's own comment
    /// explaining it, and <see cref="The_registry_export_builds_the_registry_before_it_snapshots"/>
    /// went green on a crate with the defect back in it. A census that reads prose is satisfied by
    /// prose. Everything from <c>//</c> to the end of a line goes, which over this crate is exact
    /// — no string literal in it contains that pair — and is wrong in the safe direction anyway: a
    /// stripped literal can only make a search fail to find something.</para>
    /// </remarks>
    private static string ExportBody(string symbol)
    {
        string source = Read(ShimSource);

        int start = source.IndexOf("fn " + symbol, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{ShimSource} declares no `{symbol}`. The export census above is what says whether "
                + "that is a rename or a removal; this test needs the body either way.");

        // Closing on the ATTRIBUTE is closing on the next EXPORT only while every attribute in
        // the crate opens one of this ABI's, and this is what says so. A `#[no_mangle]` on
        // anything else — a static, an export of another prefix — would truncate the body early
        // and could red the ordering guard below on a crate that is correct; both regexes read
        // the same text, so the counts are comparable without parsing either.
        NoMangle().Count(source).ShouldBe(
            Export().Count(source),
            $"{ShimSource} carries a no-mangle attribute that does not open one of this ABI's "
                + "exports, and this reader closes a body on the next attribute. Give the closer "
                + "something narrower to stop at, or move the odd symbol out of this file.");

        Match next = NoMangle().Match(source, start);
        string body = next.Success ? source[start..next.Index] : source[start..];

        // And it DID close: `start` is the declaration, past this export's own attribute, so a
        // body that still carries a whole export is one that ran past the end of its own. That is
        // what a closer blind to a spelling `Export` reads does — it returns everything to EOF,
        // and every search below then measures the crate rather than this function.
        Export().Count(body).ShouldBe(
            0,
            $"the body read for `{symbol}` runs into a later export of {ShimSource}, so anything "
                + "looked for in it may belong to another function. The closer and `Export` have "
                + $"to agree about what opens an export — both read {nameof(NoMangleAttribute)}.");

        return string.Join(
            '\n',
            body.Split('\n').Select(static line =>
            {
                int comment = line.IndexOf("//", StringComparison.Ordinal);
                return comment < 0 ? line : line[..comment];
            }));
    }

    /// <summary>Every entry point the managed adapter declares a <c>[LibraryImport]</c> for.</summary>
    /// <returns>The entry-point names, in source order.</returns>
    private static string[] ImportedEntryPoints() =>
        [.. Import().Matches(AdapterSource()).Select(static match => match.Groups["name"].Value)];

    /// <summary>The adapter's source text.</summary>
    /// <returns>The file's text.</returns>
    private static string AdapterSource() => Read(Adapter);

    /// <summary>Every symbol FS-11 §5.2's fenced C block declares.</summary>
    /// <returns>The sketched symbol names, in document order.</returns>
    private static string[] SketchedSymbols()
    {
        string section = Section(Fs11, NativeIntegration);

        const string Fence = "```";
        int open = section.IndexOf(Fence + "c", StringComparison.Ordinal);
        open.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{Fs11} §5 no longer carries a fenced C block, which is where the ABI sketch lives.");

        int close = section.IndexOf(Fence, open + Fence.Length + 1, StringComparison.Ordinal);
        close.ShouldBeGreaterThan(open, $"{Fs11} §5's fenced C block is not closed.");

        return [.. Symbol().Matches(section[open..close]).Select(static match => match.Value).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>One <c>##</c> section, closed by the next heading of the same level.</summary>
    /// <param name="relativePath">The document, repo-relative and forward-slashed.</param>
    /// <param name="heading">The heading that opens the section.</param>
    /// <returns>The section text.</returns>
    private static string Section(string relativePath, string heading)
    {
        string document = Read(relativePath);

        int start = document.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{heading}' is gone from {relativePath}.");

        int end = document.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);

        return end < 0 ? document[start..] : document[start..end];
    }

    /// <summary>Reads a repo file by its forward-slashed relative path.</summary>
    /// <param name="relativePath">The path below the repo root.</param>
    /// <returns>The file's text.</returns>
    private static string Read(string relativePath)
    {
        string path = Path.Combine(RepoPaths.Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        File.Exists(path).ShouldBeTrue($"'{relativePath}' is not there — update this test.");

        return File.ReadAllText(path);
    }

    /// <summary>
    /// A Rust C-ABI export: the no-mangle attribute (<see cref="NoMangleAttribute"/>, both
    /// spellings), then the <c>extern "C"</c> function it sits on. Matching the attribute AND the
    /// declaration is what keeps a symbol merely NAMED in a doc comment out of the census.
    /// </summary>
    [GeneratedRegex(
        NoMangleAttribute + """\s*(?:\#\[[^\]]*\]\s*)*pub\s+(?:unsafe\s+)?extern\s+"C"\s+fn\s+(?<name>rendlio_recalc_v1_[a-z0-9_]+)""",
        RegexOptions.CultureInvariant)]
    private static partial Regex Export();

    /// <summary>
    /// The no-mangle attribute on its own — what closes one export's body at the next one's
    /// declaration. The same constant <see cref="Export"/> opens on, so the pair cannot drift.
    /// </summary>
    [GeneratedRegex(NoMangleAttribute, RegexOptions.CultureInvariant)]
    private static partial Regex NoMangle();

    /// <summary>Any symbol carrying the ABI's one prefix.</summary>
    [GeneratedRegex(@"rendlio_recalc_v1_[a-z0-9_]+", RegexOptions.CultureInvariant)]
    private static partial Regex Symbol();

    /// <summary>
    /// A managed import's named entry point. The prefix is deliberately NOT part of the pattern:
    /// an import that named a symbol outside the ABI's revision has to be read by this census in
    /// order to be refused by it, and a pattern that only matched <c>_v1_</c> would parse such a
    /// declaration to nothing and report a missing import instead.
    /// </summary>
    [GeneratedRegex(@"EntryPoint\s*=\s*""(?<name>[A-Za-z0-9_]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex Import();

    /// <summary>The import attribute itself, whether or not it names an entry point.</summary>
    [GeneratedRegex(@"\[LibraryImport\(", RegexOptions.CultureInvariant)]
    private static partial Regex Declaration();
}
