using System.IO.Compression;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Rendlio.Sheets.Tests;

/// <summary>
/// The package <c>Rendlio.Sheets</c> as <c>dotnet pack</c> makes it: what is in it, what a program sees of it, and a
/// new program that has nothing but it (FS-14 §2 and §9).
/// </summary>
public sealed class PackageTests(PackedLibrary package) : IClassFixture<PackedLibrary>
{
    private static readonly string[] Frameworks = ["net8.0", "net10.0"];

    [Fact]
    public void It_holds_one_assembly_for_each_framework_and_what_belongs_to_it()
    {
        package.Entries.Keys
            .Where(static name => !name.StartsWith("package/", StringComparison.Ordinal)
                && !name.StartsWith("_rels/", StringComparison.Ordinal)
                && !name.StartsWith("licenses/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ShouldBe(
            [
                "LICENSE.txt",
                "NOTICE",
                "Rendlio.Sheets.nuspec",
                "[Content_Types].xml",
                "lib/net10.0/Rendlio.Sheets.dll",
                "lib/net10.0/Rendlio.Sheets.xml",
                "lib/net8.0/Rendlio.Sheets.dll",
                "lib/net8.0/Rendlio.Sheets.xml",
                "runtimes/linux-x64/native/librendlio_recalc_shim.so",
                "runtimes/osx-arm64/native/librendlio_recalc_shim.dylib",
                "runtimes/win-x64/native/rendlio_recalc_shim.dll",
            ]);

        // The licences the command line puts beside itself, but for the packages that bring their own here.
        string[] licences = [.. Directory.EnumerateFiles(Path.Combine(Programs.CommandLineFolder, "licenses"))
            .Select(static file => Path.GetFileName(file))
            .Where(static name => !name.StartsWith("SkiaSharp-HarfBuzzSharp-", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)];
        licences.ShouldNotBeEmpty();
        package.Entries.Keys.Where(static name => name.StartsWith("licenses/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ShouldBe(licences.Select(static name => "licenses/" + name));
    }

    [Fact]
    public void A_program_sees_only_types_of_Rendlio_Sheets()
    {
        foreach (string framework in Frameworks)
        {
            byte[] assembly = package.Entries[$"lib/{framework}/Rendlio.Sheets.dll"];

            OutsideTheNamespace(assembly).ShouldBeEmpty();
            PublicTypes(assembly).ShouldContain("Rendlio.Sheets.SheetsConverter");
            PublicTypes(assembly).Select(static name => name.Split('.')[^1])
                .ShouldAllBe(static name => name.StartsWith("Sheets", StringComparison.Ordinal));
        }

        // The check sees a public type of the engine where there is one.
        OutsideTheNamespace(File.ReadAllBytes(Path.Combine(Programs.CommandLineFolder, "Rendlio.Engine.dll")))
            .ShouldContain("Rendlio.Engine.ConversionEngine");
    }

    [Fact]
    public void Its_documentation_is_that_of_its_public_types()
    {
        foreach (string framework in Frameworks)
        {
            string xml = System.Text.Encoding.UTF8.GetString(package.Entries[$"lib/{framework}/Rendlio.Sheets.xml"]);
            string[] members = [.. XDocument.Parse(xml).Descendants("member").Select(static member => member.Attribute("name")!.Value)];

            members.ShouldContain("T:Rendlio.Sheets.SheetsConverter");

            // But for what the regular expression generator writes about the one expression it compiles.
            members.Where(static name => !name.Contains("CodePattern", StringComparison.Ordinal)
                    && !name.Contains("RegularExpressions.Generated", StringComparison.Ordinal))
                .ShouldAllBe(static name => name.Substring(2).StartsWith("Rendlio.Sheets.Sheets", StringComparison.Ordinal));
            // Words of the papers of this repository, which mean nothing to a caller. Written so that no search finds them here.
            Regex.Matches(xml, @"docs/interna[l]|(?i:work[ ]item)|w[i]-[0-9a-f]{8}|FS-[0-9]{2}|RE-[0-9]+").ShouldBeEmpty();
        }
    }

    [Fact]
    public void It_embeds_what_the_engine_projects_embed()
    {
        string[] engine =
        [
            .. Directory.EnumerateFiles(Programs.CommandLineFolder, "Rendlio.*.dll")
                .SelectMany(static file => Resources(File.ReadAllBytes(file)))
                .Order(StringComparer.Ordinal),
        ];

        engine.Length.ShouldBeGreaterThan(20);
        Resources(package.Entries["lib/net8.0/Rendlio.Sheets.dll"]).Order(StringComparer.Ordinal).ShouldBe(engine);
        Resources(package.Entries["lib/net10.0/Rendlio.Sheets.dll"]).Order(StringComparer.Ordinal).ShouldBe(engine);
    }

    [Fact]
    public void It_asks_for_the_packages_a_program_needs_to_run_and_for_no_tool_of_this_repository()
    {
        using var nuspec = new MemoryStream(package.Entries["Rendlio.Sheets.nuspec"]);
        XElement[] groups = [.. XDocument.Load(nuspec).Descendants().Where(static element => element.Name.LocalName == "group")];
        groups.Select(static group => group.Attribute("targetFramework")!.Value).ShouldBe(Frameworks, ignoreOrder: true);

        foreach (XElement group in groups)
        {
            string[] ids = [.. group.Elements().Select(static dependency => dependency.Attribute("id")!.Value)];

            // No other package brings these two, and on Windows nobody would notice that they are gone.
            ids.ShouldContain("SkiaSharp.NativeAssets.Linux.NoDependencies");
            ids.ShouldContain("HarfBuzzSharp.NativeAssets.Linux");
            ids.ShouldAllBe(static id => !id.StartsWith("Rendlio", StringComparison.Ordinal) && !id.Contains("Analyzers", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_new_program_with_only_this_package_converts_a_workbook()
    {
        using var folder = new Folder();
        string workbook = folder.Workbook();
        string program = NewProgram(folder);

        (int built, string said) = Programs.Dotnet(program, ["build", "-c", "Release", "-nologo"]);
        built.ShouldBe(0, said);

        foreach (string framework in Frameworks)
        {
            string assembly = Path.Combine(program, "bin", "Release", framework, "program.dll");
            string pdf = folder.At(framework + ".pdf");

            Programs.Dotnet(program, [assembly, workbook, pdf]).ShouldBe((0, "6 pages" + Environment.NewLine));
            File.ReadAllBytes(pdf).AsSpan(0, 5).SequenceEqual("%PDF-"u8).ShouldBeTrue();

            // The two safety settings of a server hold for the library as for the command line.
            (int small, string tooLarge) = Programs.Dotnet(program, [assembly, workbook, pdf], ("RENDLIO_MAX_FILE_SIZE", "100"));
            small.ShouldNotBe(0);
            tooLarge.ShouldContain("SheetsResourceLimitException");
            tooLarge.ShouldContain("RENDLIO_MAX_FILE_SIZE");

            (int closed, string sandbox) = Programs.Dotnet(program, [assembly, workbook, pdf, "system fonts"], ("RENDLIO_SANDBOX", "1"));
            closed.ShouldNotBe(0);
            sandbox.ShouldContain("RENDLIO_SANDBOX=1 is set for this process");
            (closed, sandbox) = Programs.Dotnet(program, [assembly, workbook, pdf, "folder", folder.Path], ("RENDLIO_SANDBOX", "1"));
            closed.ShouldNotBe(0);
            sandbox.ShouldContain("RENDLIO_SANDBOX=1 is set for this process");

            (closed, sandbox) = Programs.Dotnet(program, [assembly, workbook, pdf, "strict"], ("RENDLIO_SANDBOX", "1"));
            closed.ShouldNotBe(0);
            sandbox.ShouldContain("RENDLIO_SANDBOX=1 is set for this process, and it refuses Recalculate StrictV1");

            // A limit that cannot be read is no reason to go on without it.
            (int mistyped, string timeout) = Programs.Dotnet(program, [assembly, workbook, pdf], ("RENDLIO_TIMEOUT", "soon"));
            mistyped.ShouldNotBe(0);
            timeout.ShouldContain("InvalidOperationException");
            timeout.ShouldContain("RENDLIO_TIMEOUT");

            // Those that decide how a document looks are the command's alone, which refuses these values.
            Programs.Dotnet(program, [assembly, workbook, pdf], ("RENDLIO_CULTURE", "nowhere"), ("RENDLIO_RECALCULATE", "nowhere"))
                .ShouldBe((0, "6 pages" + Environment.NewLine));
        }
    }

    private string NewProgram(Folder folder)
    {
        string program = folder.Inner("program");
        File.Copy(Path.Combine(Programs.Root, "global.json"), Path.Combine(program, "global.json"));
        File.WriteAllText(Path.Combine(program, "program.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFrameworks>{string.Join(';', Frameworks)}</TargetFrameworks>
                <ImplicitUsings>enable</ImplicitUsings>
                <UseAppHost>false</UseAppHost>
                <NuGetAudit>false</NuGetAudit>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Rendlio.Sheets" Version="{package.Version}" />
              </ItemGroup>
            </Project>
            """);
        // It says itself why it was refused. On Windows an exception that nobody catches goes through the system's error reporting
        // first: about ten seconds for each of the ten refusals below, a fifth of a second when it is caught.
        File.WriteAllText(Path.Combine(program, "Program.cs"), """
            using Rendlio.Sheets;
            try
            {
                SheetsConversionResult result = SheetsConverter.Convert(args[0], args[1], new()
                {
                    UseSystemFonts = args is [_, _, "system fonts"],
                    FontDirectories = args is [_, _, "folder", var fonts] ? [fonts] : [],
                    Recalculate = args is [_, _, "strict"] ? SheetsRecalculation.StrictV1 : SheetsRecalculation.Auto,
                });
                Console.WriteLine($"{result.PageCount} pages");
                return 0;
            }
            catch (Exception refused)
            {
                Console.Error.WriteLine(refused);
                return 1;
            }
            """);

        // The package from the folder it was packed into, the others from where this repository's restore put them, and
        // nothing from the network. The program's own package folder keeps this build of the package out of the user's.
        File.WriteAllText(Path.Combine(program, "nuget.config"), $"""
            <configuration>
              <config><clear /><add key="globalPackagesFolder" value="packages" /></config>
              <fallbackPackageFolders><clear /><add key="restored" value="{PackedLibrary.RestoredPackages}" /></fallbackPackageFolders>
              <packageSources><clear /><add key="packed" value="{package.FolderPath}" /></packageSources>
            </configuration>
            """);
        return program;
    }

    // The check of FS-14 §2: every type another assembly can see is in the namespace Rendlio.Sheets.
    private static string[] OutsideTheNamespace(byte[] assembly) =>
        [.. PublicTypes(assembly).Where(static name => name.LastIndexOf('.') is var dot && (dot < 0 || name[..dot] != "Rendlio.Sheets"))];

    private static string[] PublicTypes(byte[] assembly) => Read(assembly, static reader =>
        reader.TypeDefinitions
            .Select(reader.GetTypeDefinition)
            .Where(static type => (type.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.Public)
            .Select(type => $"{reader.GetString(type.Namespace)}.{reader.GetString(type.Name)}"));

    private static string[] Resources(byte[] assembly) => Read(assembly, static reader =>
        reader.ManifestResources.Select(handle => reader.GetString(reader.GetManifestResource(handle).Name)));

    private static string[] Read(byte[] assembly, Func<MetadataReader, IEnumerable<string>> read)
    {
        using var file = new PEReader(new MemoryStream(assembly));
        return [.. read(file.GetMetadataReader())];
    }
}

/// <summary>The package, packed once from the build under test into a folder of its own.</summary>
public sealed class PackedLibrary : IDisposable
{
    private readonly Folder _folder = new();

    /// <summary>Packs it.</summary>
    public PackedLibrary()
    {
        // Files in the place of the formula library, which a checkout does not have. The names are the real ones.
        string native = _folder.Inner("native");
        foreach (string file in new[] { "win-x64/rendlio_recalc_shim.dll", "linux-x64/librendlio_recalc_shim.so", "osx-arm64/librendlio_recalc_shim.dylib" })
        {
            string path = Path.Combine(native, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "not a library");
        }

        // A version of this run alone: NuGet takes a version that one of its folders already holds from there and does not look at
        // the package just packed.
        FolderPath = _folder.Inner("packed");
        (int exitCode, string said) = Programs.Dotnet(
            Programs.Root,
            [
                "pack", "src/Rendlio.Sheets", "--no-build", "-c", Programs.Configuration, "-o", FolderPath, "-nologo",
                $"-p:RendlioNativeArtifactsRoot={native}{Path.DirectorySeparatorChar}",
                $"-p:PackageVersion=1.0.0-tests.{Guid.NewGuid():N}",
            ]);
        exitCode.ShouldBe(0, said);

        string packed = Directory.EnumerateFiles(FolderPath, "*.nupkg").ShouldHaveSingleItem();
        Version = Path.GetFileNameWithoutExtension(packed)["Rendlio.Sheets.".Length..];
        using ZipArchive zip = ZipFile.OpenRead(packed);
        Entries = zip.Entries.ToDictionary(static entry => entry.FullName, Bytes, StringComparer.Ordinal);
    }

    /// <summary>The folder that <c>dotnet restore</c> put this repository's packages into.</summary>
    internal static string RestoredPackages
    {
        get
        {
            using var assets = JsonDocument.Parse(
                File.ReadAllBytes(Path.Combine(Programs.Root, "src", "Rendlio.Sheets", "obj", "project.assets.json")));
            return assets.RootElement.GetProperty("packageFolders").EnumerateObject().First().Name;
        }
    }

    internal string FolderPath { get; }

    internal string Version { get; }

    internal IReadOnlyDictionary<string, byte[]> Entries { get; }

    /// <summary>Deletes it.</summary>
    public void Dispose() => _folder.Dispose();

    private static byte[] Bytes(ZipArchiveEntry entry)
    {
        using var bytes = new MemoryStream();
        using Stream stream = entry.Open();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }
}
