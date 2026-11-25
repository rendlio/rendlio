using System.Diagnostics;
using System.IO.Compression;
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
/// package, and the two guards release.yml runs beside the push ask whether the package carries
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
            + "nothing else, so nothing downstream would have caught it.");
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
    /// than being skipped, so a new kind of text file cannot enter the package unswept.
    /// </summary>
    public static readonly string[] TextExtensions =
        [".xml", ".md", ".nuspec", ".json", ".txt", ".rels", ".psmdcp"];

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
    private static string DotnetHost { get; } =
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet";

    /// <summary>
    /// Variables MSBuild exports to its children, removed for the reason
    /// <see cref="BuildOutputPathTests"/> removes them: the test host is itself a descendant of an
    /// MSBuild invocation, so leaving them in place could point the nested one at a different SDK
    /// than <c>global.json</c> pins. The case is stronger here than there — that neighbour only
    /// evaluates a project (<c>-getProperty</c>, no targets) where this one spawns an MSBuild that
    /// builds and writes a package.
    /// </summary>
    private static readonly string[] LeakedMsbuildVariables =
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
