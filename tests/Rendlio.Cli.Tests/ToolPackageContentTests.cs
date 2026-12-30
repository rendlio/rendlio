using System.Diagnostics;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Cli.Tests;

/// <summary>
/// What the <c>Rendlio.Sheets.Tool</c> package actually contains, read out of a package this class
/// packed.
/// </summary>
/// <remarks>
/// <para>
/// This repository has one packable project and it produces the first artefact that will leave the
/// tree for a public feed. Every gate stopped short of its contents: the build never opens a
/// package, and the guards release.yml runs beside the push ask whether the package carries
/// <c>LICENSE.txt</c>, <c>NOTICE</c> and <c>README.md</c>. None of them asks what is in it. So the shape of the
/// artefact was whatever the SDK's publish defaults happened to produce, and what they produced was
/// the XML documentation file of all 14 engine assemblies: 4.6 MB nobody can read, because a global
/// tool's payload is never a compile-time reference and no consumer's IntelliSense ever opens one.
/// </para>
/// <para>
/// Dead weight is the smaller half. Those files are the engine's <c>&lt;remarks&gt;</c> prose,
/// written for the private tree, and they carried its evidence paths and its tracker-process
/// vocabulary verbatim — 20 occurrences across five of them, measured on the package this change
/// started from. A public feed is a publication channel, and it was an unswept one.
/// <c>src/Rendlio.Cli</c> now turns those copies off; these rows are what stops them growing back,
/// and they hold the artefact rather than the property, because the property is an SDK spelling
/// that a later SDK is free to change while the package quietly regrows.
/// </para>
/// <para>
/// One row is the exception and says so where it stands:
/// <see cref="The_self_contained_archives_publish_no_documentation_either"/> holds the property,
/// because the second artefact this project's publish becomes — the four self-contained archives
/// release.yml attaches to the release — is 91 MB apiece and cannot be built to be read. It was
/// carrying the same 14 files for the same reason, and the same one property settles both.
/// </para>
/// <para>
/// The detectors below necessarily spell the text they look for. Nothing here can match itself:
/// this file is not in the package. That is the difference from
/// <see cref="RegexMatchTimeoutPolicyTests"/>, which sweeps the tree it lives in and has to
/// exempt itself by name.
/// </para>
/// <para>
/// Sited in this project for the reason <see cref="BuildOutputPathTests"/> and
/// <see cref="ReleaseDateStampPlumbingTests"/> are: packaging invariants no library owns are
/// asserted beside the project that carries them, and the nested-MSBuild machinery already lives
/// here.
/// </para>
/// </remarks>
/// <param name="package">The packed package, built once for the class.</param>
public sealed class ToolPackageContentTests(PackedTool package) : IClassFixture<PackedTool>
{
    /// <summary>
    /// The folder a <c>PackAsTool</c> package puts its payload in — <c>tools/</c> is NuGet's,
    /// <c>net10.0</c> this project's single target framework, <c>any</c> the RID-less publish.
    /// Spelled whole rather than globbed, so a package that stopped producing it would fail the
    /// rows below instead of satisfying them with an empty set.
    /// </summary>
    private const string ToolFolder = "tools/net10.0/any/";

    /// <summary>
    /// The one XML file that belongs in the package: NuGet's own tool manifest, which is what makes
    /// the command resolvable after <c>dotnet tool install</c>. It is not documentation and must
    /// survive every rule here.
    /// </summary>
    private const string ToolManifest = ToolFolder + "DotnetToolSettings.xml";

    /// <summary>
    /// Text belonging to the private tree that must not reach a user artefact, each with what a
    /// reader would make of it if it did. Regular expressions rather than literals, because one of
    /// the three is a shape rather than a word.
    /// </summary>
    /// <remarks>
    /// These three and no wider net: each is decidable. A sweep for the internal role names would
    /// not be: they are ordinary words with other uses.
    /// </remarks>
    public static TheoryData<string, string> PrivateVocabulary { get; } = new()
    {
        {
            "docs/internal",
            "a path into the private documentation tree, which exists in neither the package nor "
                + "any public checkout, so a reader who follows it finds nothing"
        },
        {
            "(?i)work item",
            "the tracker's internal process vocabulary, which names a workflow no consumer of this "
                + "package takes part in"
        },
        {
            "wi-[0-9a-f]{8}",
            "an internal work-tracking id, which identifies nothing a reader of this package can "
                + "look up"
        },
    };

    /// <summary>
    /// Prose carrying each pattern. The control for
    /// <see cref="The_detectors_match_the_prose_they_were_written_for"/>: without it, a detector
    /// that had stopped matching anything at all would report a clean package forever.
    /// </summary>
    /// <remarks>
    /// The first two are transcribed from the packaged documentation as it stood before this
    /// change, down to the surrounding words. The third is synthesised, because that shape never
    /// reached a text entry: it reached the assemblies, as the absolute build directory this
    /// repository's worktrees compile in, and <see cref="PackedTool.BinaryExtensions"/> says
    /// why those are out of scope. Its detector is swept for anyway — a shape a person could type
    /// into a doc comment tomorrow is worth a row before it appears, not after.
    /// </remarks>
    public static TheoryData<string, string> PrivateVocabularySamples { get; } = new()
    {
        { "docs/internal", "evidence <c>docs/internal/oracle-probes/FS-04-open-1-8.md</c> §3" },
        { "(?i)work item", "an FS-12 edit and a Feature work item, never a silent addition" },
        { "wi-[0-9a-f]{8}", "a synthetic id of the banned shape: wi-0123abcd" },
    };

    /// <summary>
    /// The runtime identifiers release.yml publishes a self-contained CLI archive for, in its
    /// order. One row each rather than one representative: the claim being held is about four
    /// artefacts, and "the other three follow by the same mechanism" is the kind of inference this
    /// repository does not accept in place of a measurement.
    /// </summary>
    public static TheoryData<string> ArchiveRuntimeIdentifiers { get; } = new()
    {
        "win-x64",
        "linux-x64",
        "linux-arm64",
        "osx-arm64",
    };

    /// <summary>
    /// The two properties the SDK derives from <c>PublishDocumentationFiles</c>, which are what the
    /// publish itself reads. Named rather than globbed so a failure says which half regrew.
    /// </summary>
    private static readonly string[] DerivedDocumentationProperties =
        ["PublishDocumentationFile", "PublishReferencesDocumentationFiles"];

    /// <summary>
    /// How long one evaluation may take before it is a hang rather than a slow box. This child runs
    /// no target at all: it evaluates the project and prints two values, which is well under a second
    /// on an idle computer. With the computer at work the same kind of call took 60 to 97 seconds
    /// (measured on 2026-12-30), so it gets <c>PackedTool</c>'s bound all the same.
    /// </summary>
    private const int EvaluationPatienceMilliseconds = 600_000;

    [Fact]
    public void The_package_carries_no_assembly_documentation_file()
    {
        string[] documentation =
            [.. package.EntryNames
                .Where(static name => name.StartsWith(ToolFolder, StringComparison.Ordinal))
                .Where(static name => name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                .Where(static name => !string.Equals(name, ToolManifest, StringComparison.Ordinal))];

        documentation.ShouldBeEmpty(
            $"{package.Description} ships the XML documentation of assemblies nobody compiles "
            + "against: a global tool's payload is never a compile-time reference, so no consumer "
            + "can read a word of it. src/Rendlio.Cli sets <PublishDocumentationFiles>false</…> to "
            + "keep it out while GenerateDocumentationFile stays on for the analyzers that need "
            + "it — if that property has been removed, or a newer SDK has stopped honouring it, "
            + "this row is where it shows.");
    }

    [Theory]
    [MemberData(nameof(PrivateVocabulary))]
    public void No_text_entry_carries_private_tree_vocabulary(string pattern, string wouldBeReadAs)
    {
        var detector = new Regex(pattern, RegexOptions.None);

        string[] carriers =
            [.. package.TextEntries
                .Where(entry => detector.IsMatch(entry.Value))
                .Select(static entry => entry.Key)];

        carriers.ShouldBeEmpty(
            $"{package.Description} carries '{pattern}' — {wouldBeReadAs}. Whatever put it there "
            + "opened a publication channel for text written for the private tree, and the guards "
            + "release.yml runs beside the push read the package for LICENSE.txt, NOTICE and "
            + "README.md and nothing else, so nothing downstream would have caught it.");
    }

    [Theory]
    [MemberData(nameof(PrivateVocabularySamples))]
    public void The_detectors_match_the_prose_they_were_written_for(string pattern, string sample)
    {
        // The sweep above is a negative, and a negative holds just as well for a detector that
        // matches nothing at all. These samples are prose the package really carried.
        new Regex(pattern, RegexOptions.None).IsMatch(sample).ShouldBeTrue(
            $"'{pattern}' no longer matches '{sample}', so the sweep it drives asserts nothing.");
    }

    [Fact]
    public void Every_entry_is_classified_as_text_or_as_binary()
    {
        string[] unclassified =
            [.. package.EntryNames
                .Select(static name => Path.GetExtension(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(static extension =>
                    !PackedTool.TextExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase)
                    && !PackedTool.BinaryExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))];

        unclassified.ShouldBeEmpty(
            $"{package.Description} carries extensions this class has never seen. The vocabulary "
            + "sweep reads PackedTool.TextExtensions and nothing else, so an unlisted extension is "
            + "content shipping unswept: decide which of the two lists it belongs in rather than "
            + "leaving it out of both.");
    }

    [Fact]
    public void The_package_is_still_a_tool_package_with_a_payload_and_a_readme()
    {
        // The oracle for the rules above, every one of which a package that had simply stopped
        // producing a tool folder would satisfy by being empty.
        package.EntryNames.ShouldContain(ToolManifest);
        package.EntryNames.ShouldContain("README.md");
        package.EntryNames.ShouldContain(ToolFolder + "Rendlio.Cli.dll");
    }

    [Fact]
    public void Nothing_is_in_the_package_that_nothing_in_it_refers_to()
    {
        // PDFsharp's package brings nine assemblies and the engine needs three; one of the others embeds
        // six fonts that Microsoft licenses for its own products only, and 1.0.2 shipped it. So the rule
        // is about every assembly and names none: start at the command, follow the references, and what
        // is never reached does not belong in a download (docs/adr/022).
        Dictionary<string, string[]> references = ReferencesByAssembly();
        references.ShouldContainKey("Rendlio.Cli");

        var reached = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>(["Rendlio.Cli"]);
        while (pending.TryPop(out string? name))
        {
            if (references.TryGetValue(name, out string[]? next) && reached.Add(name))
            {
                Array.ForEach(next, pending.Push);
            }
        }

        references.Keys.Except(reached).ShouldBeEmpty(
            $"{package.Description} carries assemblies that nothing in it refers to. src/Rendlio.Cli says "
            + "which files of a package it keeps out (KeepUnusedPackageFilesOut); add these there, or, if one "
            + "is loaded by name at run time, say so here.");
    }

    [Fact]
    public void Everything_an_assembly_in_the_package_refers_to_is_there()
    {
        // The other direction. src/Rendlio.Cli names the assemblies of PDFsharp it KEEPS, so one that a
        // later PDFsharp needs would stay out in silence, and the command would fail on a user's computer
        // at the first page that reaches it. What the package does not hold, .NET itself has to.
        Dictionary<string, string[]> references = ReferencesByAssembly();
        HashSet<string> dotnet =
        [
            .. Directory.EnumerateFiles(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "*.dll")
                .Select(static file => Path.GetFileNameWithoutExtension(file)),
        ];

        string[] missing =
        [
            .. references
                .SelectMany(static assembly => assembly.Value.Select(name => $"{name} (for {assembly.Key})"))
                .Where(line => line.Split(' ')[0] is var name && !references.ContainsKey(name) && !dotnet.Contains(name))
                .Order(StringComparer.Ordinal),
        ];

        missing.ShouldBeEmpty(
            $"{package.Description} lacks assemblies that others in it refer to. If src/Rendlio.Cli keeps them "
            + "out (KeepUnusedPackageFilesOut), they are used now and belong in the package.");
    }

    /// <summary>Every managed assembly in the tool folder, with the assemblies it refers to.</summary>
    private Dictionary<string, string[]> ReferencesByAssembly()
    {
        var references = new Dictionary<string, string[]>(StringComparer.Ordinal);
        using ZipArchive archive = ZipFile.OpenRead(package.PackagePath);
        foreach (ZipArchiveEntry entry in archive.Entries.Where(static entry =>
            entry.FullName.StartsWith(ToolFolder, StringComparison.Ordinal)
            && entry.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
        {
            using var bytes = new MemoryStream((int)entry.Length);
            using (Stream stream = entry.Open())
            {
                stream.CopyTo(bytes);
            }

            bytes.Position = 0;
            using var image = new PEReader(bytes);
            if (!image.HasMetadata)
            {
                continue;
            }

            MetadataReader metadata = image.GetMetadataReader();
            references[Path.GetFileNameWithoutExtension(entry.Name)] =
            [
                .. metadata.AssemblyReferences.Select(handle =>
                    metadata.GetString(metadata.GetAssemblyReference(handle).Name)),
            ];
        }

        return references;
    }

    [Fact]
    public void Every_engine_assembly_in_the_package_has_its_portable_pdb_beside_it()
    {
        // The deliberate half of the same publish default. FS-10 §4's exit 5 is the path for a bug
        // that escaped every handler, and a portable PDB beside the assembly is what gives its
        // stack trace a file and a line — on the machine that failed, which is the one place the
        // .snupkg cannot help. That trace runs through the ENGINE, so what has to hold is the
        // pairing, not a count: `-p:AllowedReferenceRelatedFileExtensions=none` is the sibling knob
        // for this same PropertyGroup and the likeliest next edit in it, and it drops all thirteen
        // reference PDBs while keeping Rendlio.Cli.pdb — a state a non-zero count cannot tell from
        // the one this row exists to forbid. Pairing also survives an engine assembly being added,
        // which a hard count would not.
        string[] engineAssemblies =
            [.. package.EntryNames
                .Where(static name => name.StartsWith(ToolFolder, StringComparison.Ordinal))
                .Where(static name => name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                .Where(static name =>
                    Path.GetFileName(name).StartsWith("Rendlio.", StringComparison.Ordinal))];

        // Self-check: the pairing below holds vacuously over an empty set, which is the same shape
        // of green this row was rewritten to close.
        engineAssemblies.ShouldNotBeEmpty(
            $"{package.Description} carries no engine assembly at all, so the pairing below would "
            + "pass over nothing.");

        string[] unsymbolised =
            [.. engineAssemblies.Where(name => !package.EntryNames.Contains(
                Path.ChangeExtension(name, ".pdb"), StringComparer.Ordinal))];

        unsymbolised.ShouldBeEmpty(
            $"{package.Description} ships these engine assemblies with no portable PDB beside "
            + "them, so an FS-10 §4 exit 5 raised through any of them reports a stack trace with "
            + "no file and no line on the machine that failed. Dropping them is a decision to take "
            + "deliberately in src/Rendlio.Cli — not a side effect of a property turned off for "
            + "the XML docs.");
    }

    [Fact]
    public void The_symbol_package_is_produced_beside_it()
    {
        // IncludeSymbols + SymbolPackageFormat=snupkg, from the root Directory.Build.props, and
        // release.yml pushes it alongside. The pack that produced the package is the only place it
        // is observable: a pack that silently stopped emitting one would publish a release with no
        // symbol-server story and nothing would say so.
        File.Exists(package.SymbolPackagePath).ShouldBeTrue(
            $"'{package.SymbolPackagePath}' was not produced beside the package.");
    }

    [Theory]
    [MemberData(nameof(ArchiveRuntimeIdentifiers))]
    public void The_self_contained_archives_publish_no_documentation_either(string runtimeIdentifier)
    {
        // The package is not the only artefact this project's publish becomes. release.yml also
        // publishes a self-contained single-file CLI per RID and attaches the four archives to the
        // release, and before src/Rendlio.Cli turned the property off they carried the same 14 XML
        // files: measured on win-x64, 4 630 618 bytes, and 20 hits for the detectors above across
        // Layout, Model, NumberFormats, Ooxml and Text — the same five files, because it is the
        // same publish. The csproj says both channels are settled; this is the half of that
        // sentence the rows above cannot see.
        //
        // Evaluated rather than published. Holding the artefact is what every other row here does
        // and is the better test, but one self-contained archive is 91 MB and there are four of
        // them, which is not a thing to build twice per CI run. So this row reads the two
        // properties the publish itself reads, under the RID and the SelfContained the archive is
        // built with — the shape of a regression it would miss (the SDK renaming the properties)
        // is one the package rows above would catch on the next run, since both channels are the
        // one publish.
        Dictionary<string, string> resolved =
            Evaluate(runtimeIdentifier, DerivedDocumentationProperties);

        // Both are conventionally empty here rather than "false": the SDK derives them only when
        // the parent is 'true', and every condition that consumes them tests for 'true'. So the
        // assertion is "not enabled", which is what the publish actually branches on.
        string[] enabled =
            [.. resolved
                .Where(static property =>
                    string.Equals(property.Value, "true", StringComparison.OrdinalIgnoreCase))
                .Select(static property => property.Key)
                .Order(StringComparer.Ordinal)];

        enabled.ShouldBeEmpty(
            $"A {runtimeIdentifier} archive publish of src/Rendlio.Cli would copy assembly XML "
            + "documentation into the archive release.yml attaches to the release, for the same "
            + "reason the package used to carry it. If <PublishDocumentationFiles>false</…> was "
            + "removed, the package rows above say so too; if it is still there and this row is "
            + "alone in failing, it has been given a condition that a RID or SelfContained does "
            + "not satisfy, and the csproj comment claiming both channels are settled is now "
            + "false.");
    }

    /// <summary>
    /// Asks MSBuild what <paramref name="properties"/> evaluate to for <c>src/Rendlio.Cli</c> under
    /// the archive's own switches, and returns them by name.
    /// </summary>
    /// <remarks>
    /// Evaluation only — no target runs, so no restore is needed and none happens: this resolves
    /// for a RID the repository has never restored, and writes nothing, which matters because a
    /// RID restore rewrites fifteen <c>packages.lock.json</c> files. <c>Configuration=Release</c>
    /// is passed because that is what release.yml publishes; the properties do not depend on it,
    /// and pinning it keeps the row measuring the archive rather than however the suite was built.
    /// </remarks>
    private static Dictionary<string, string> Evaluate(
        string runtimeIdentifier,
        params string[] properties)
    {
        var startInfo = new ProcessStartInfo(PackedTool.DotnetHost)
        {
            WorkingDirectory = CliTestPaths.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("msbuild");
        startInfo.ArgumentList.Add("src/Rendlio.Cli/Rendlio.Cli.csproj");

        foreach (string property in properties)
        {
            startInfo.ArgumentList.Add($"-getProperty:{property}");
        }

        startInfo.ArgumentList.Add("-p:Configuration=Release");
        startInfo.ArgumentList.Add($"-p:RuntimeIdentifier={runtimeIdentifier}");
        startInfo.ArgumentList.Add("-p:SelfContained=true");
        startInfo.ArgumentList.Add("-p:PublishSingleFile=true");
        startInfo.Environment["DOTNET_NOLOGO"] = "1";
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";

        foreach (string leaked in PackedTool.LeakedMsbuildVariables)
        {
            startInfo.Environment.Remove(leaked);
        }

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Could not start '{PackedTool.DotnetHost} msbuild'.");

        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(EvaluationPatienceMilliseconds))
        {
            process.Kill(entireProcessTree: true);

            throw new InvalidOperationException(
                $"`dotnet msbuild -getProperty` for {runtimeIdentifier} did not finish within "
                + $"{EvaluationPatienceMilliseconds} ms.");
        }

        string evaluated = stdout.GetAwaiter().GetResult();

        // An empty property prints as an empty value, so a failed evaluation would otherwise read
        // as "not enabled" and this row would pass on no information at all.
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"`dotnet msbuild -getProperty` for {runtimeIdentifier} failed with exit code "
                + $"{process.ExitCode}.\nstdout: {evaluated}"
                + $"\nstderr: {stderr.GetAwaiter().GetResult()}");
        }

        using var document = JsonDocument.Parse(evaluated);

        return document.RootElement.GetProperty("Properties").EnumerateObject().ToDictionary(
            static property => property.Name,
            static property => property.Value.GetString() ?? string.Empty,
            StringComparer.Ordinal);
    }
}

/// <summary>
/// One <c>dotnet pack</c> of <c>src/Rendlio.Cli</c> into a scratch directory, with its entry names
/// and the text of its text entries read back.
/// </summary>
/// <remarks>
/// <para>
/// A class fixture so the pack happens once for the whole class, and so the scratch directory — an
/// 80 MB package and its symbol package — is deleted when the class finishes rather than at the end
/// of the assembly's run.
/// </para>
/// <para>
/// <c>--no-build</c>, for <see cref="BuildOutputPathTests"/>'s reason and under its guarantee: the
/// build that produced this test assembly produced the CLI's output too, and the platform pin makes
/// a project-level invocation resolve the same output tree a solution build writes. It implies
/// <c>--no-restore</c>, so nothing here rewrites a restore asset another test could be reading.
/// Packing does run the publish target, which copies into the CLI's own
/// <c>bin/&lt;Configuration&gt;/&lt;TFM&gt;/publish/</c> — a directory nothing in this assembly
/// reads — and compiles nothing, so the binary the spawning suites run is left untouched.
/// </para>
/// <para>
/// The configuration comes from where this assembly was built rather than being fixed at Release,
/// so the Debug run on a developer's box packs the Debug build it actually has. Without that,
/// <c>--no-build</c> would fail outright in one of the two configurations this repository is gated
/// in.
/// </para>
/// </remarks>
public sealed class PackedTool : IDisposable
{
    /// <summary>
    /// Extensions read as text, and the whole scope of the vocabulary sweep. An entry whose
    /// extension is in neither list fails
    /// <see cref="ToolPackageContentTests.Every_entry_is_classified_as_text_or_as_binary"/> rather
    /// than being skipped, so a new kind of text file cannot enter the package unswept. The empty
    /// extension is the root <c>NOTICE</c> file, which is text and is swept like the rest.
    /// </summary>
    public static readonly string[] TextExtensions =
        [".xml", ".md", ".nuspec", ".json", ".txt", ".rels", ".psmdcp", ""];

    /// <summary>Extensions whose bytes are not prose, and which are therefore not swept.</summary>
    /// <remarks>
    /// Excluded on purpose rather than by oversight. A managed assembly and its portable PDB both
    /// embed the absolute path of the directory they were compiled in, and on this repository's
    /// worktrees that path contains an internal id — so a byte sweep of them would be
    /// reporting the machine that ran the build rather than anything about the package, and would
    /// red on every developer while staying green in CI, which sets
    /// <c>ContinuousIntegrationBuild</c> and rewrites those paths away. The finding this class
    /// exists for was prose a human wrote, in files a human can read.
    /// </remarks>
    public static readonly string[] BinaryExtensions = [".dll", ".so", ".dylib", ".pdb"];

    /// <summary>The project this repository packs — FS-00 §2's one packable project today.</summary>
    private const string Project = "src/Rendlio.Cli";

    /// <summary>
    /// How long the pack may take before it is a hang rather than a slow box. Generous against
    /// <c>CliBinary.PatienceMilliseconds</c>, because this child does real work: a no-build pack of
    /// this project writes an 80 MB package, nearly all of it the native satellites FS-00 §5's
    /// publish carries.
    /// </summary>
    private const int PatienceMilliseconds = 600_000;

    /// <summary>
    /// The muxer that launched this test host, so the pack resolves the same <c>global.json</c>
    /// SDK. Same resolution as <c>CliBinary</c> and <see cref="BuildOutputPathTests"/>.
    /// </summary>
    /// <remarks>
    /// Visible to <see cref="ToolPackageContentTests"/> because the archive row spawns the SDK too
    /// and must resolve the same one; a second copy of this line would be a second answer to a
    /// question that has one.
    /// </remarks>
    internal static string DotnetHost { get; } =
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet";

    /// <summary>
    /// Variables MSBuild exports to its children, removed for the reason
    /// <see cref="BuildOutputPathTests"/> removes them: the test host is itself a descendant of an
    /// MSBuild invocation, so leaving them in place could point the nested one at a different SDK
    /// than <c>global.json</c> pins. The case is stronger here than there — that neighbour only
    /// evaluates a project (<c>-getProperty</c>, no targets) where this one spawns an MSBuild that
    /// builds and writes a package.
    /// </summary>
    /// <remarks>
    /// Visible to <see cref="ToolPackageContentTests"/> for the reason <see cref="DotnetHost"/> is:
    /// the archive row spawns an MSBuild of its own, and a list that has to be kept in step with
    /// the SDK is worth having once per file rather than once per spawner.
    /// </remarks>
    internal static readonly string[] LeakedMsbuildVariables =
    [
        "MSBUILD_EXE_PATH",
        "MSBuildExtensionsPath",
        "MSBuildExtensionsPath32",
        "MSBuildExtensionsPath64",
        "MSBuildLoadMicrosoftTargetsReadOnly",
        "MSBuildSDKsPath",
    ];

    private readonly string _directory = Directory.CreateTempSubdirectory("rendlio-tool-pack").FullName;

    /// <summary>Packs once, and reads the package back.</summary>
    public PackedTool()
    {
        try
        {
            // bin/<Configuration>/<TFM>/ — the layout RepoBuildConfigurationTests pins, so the
            // parent of the framework directory is the configuration name `dotnet pack` needs.
            string configuration = new DirectoryInfo(CliBinary.OutputDirectory()).Parent!.Name;

            Pack(configuration);

            PackagePath = Single("*.nupkg", configuration);
            SymbolPackagePath = Single("*.snupkg", configuration);
            Description = $"The {Path.GetFileName(PackagePath)} this run packed";

            using ZipArchive package = ZipFile.OpenRead(PackagePath);

            EntryNames = [.. package.Entries.Select(static entry => entry.FullName)];
            TextEntries = package.Entries
                .Where(static entry => IsText(entry.FullName))
                .ToDictionary(static entry => entry.FullName, Read, StringComparer.Ordinal);
        }
        catch
        {
            // xUnit does not dispose a fixture whose constructor threw, and what is already on disk
            // here is most of 80 MB. The cleanup is swallowed on purpose, the way TestRig does it:
            // an 80 MB package just written and a scanner still holding it is the realistic way for
            // the delete to throw, and letting that IOException out would replace the pack failure
            // that is the actual news with a message about a temp directory.
            try
            {
                Directory.Delete(_directory, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            throw;
        }
    }

    /// <summary>The packed package.</summary>
    public string PackagePath { get; }

    /// <summary>The symbol package packed beside it.</summary>
    public string SymbolPackagePath { get; }

    /// <summary>How a failure message names the package it read.</summary>
    public string Description { get; }

    /// <summary>Every entry in the package, named as NuGet stores it: forward-slashed.</summary>
    public IReadOnlyList<string> EntryNames { get; }

    /// <summary>The text of every entry whose extension says it is text, by entry name.</summary>
    public IReadOnlyDictionary<string, string> TextEntries { get; }

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static bool IsText(string entryName) =>
        TextExtensions.Contains(Path.GetExtension(entryName), StringComparer.OrdinalIgnoreCase);

    private static string Read(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open());

        return reader.ReadToEnd();
    }

    private void Pack(string configuration)
    {
        var startInfo = new ProcessStartInfo(DotnetHost)
        {
            WorkingDirectory = CliTestPaths.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("pack");
        startInfo.ArgumentList.Add(Project);
        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add(configuration);
        startInfo.ArgumentList.Add("--no-build");
        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add(_directory);
        startInfo.Environment["DOTNET_NOLOGO"] = "1";
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";

        foreach (string leaked in LeakedMsbuildVariables)
        {
            startInfo.Environment.Remove(leaked);
        }

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Could not start '{DotnetHost} pack'.");

        // Both pipes to a reader before the bounded wait, for the deadlock reason CliBinary's own
        // drain sets out: a pack that filled a pipe while this thread sat in WaitForExit would
        // never exit, and a wedged child here is a stopped test host rather than a red row.
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(PatienceMilliseconds))
        {
            process.Kill(entireProcessTree: true);

            throw new InvalidOperationException(
                $"`dotnet pack {Project}` did not finish within {PatienceMilliseconds} ms.");
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"`dotnet pack {Project} -c {configuration} --no-build` failed with exit code "
                + $"{process.ExitCode}.\nstdout: {stdout.GetAwaiter().GetResult()}"
                + $"\nstderr: {stderr.GetAwaiter().GetResult()}");
        }
    }

    private string Single(string pattern, string configuration)
    {
        string[] found = [.. Directory.EnumerateFiles(_directory, pattern)];

        return found.Length == 1
            ? found[0]
            : throw new InvalidOperationException(
                $"Packing {Project} in {configuration} produced {found.Length} '{pattern}' files "
                + $"in '{_directory}'; exactly one was expected.");
    }
}
