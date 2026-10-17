using System.Collections.Immutable;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SkiaSharp;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §2's bundled set, held to the record that describes it.
/// <para>
/// These are the first vendored binaries in the tree, and they arrive through none of the things
/// that look at Rendlio's NuGet dependencies: <c>dotnet-CycloneDX</c> enumerates the package graph
/// and the dependency-policy gate reads <c>packages.lock.json</c>, neither of which can see an
/// <c>EmbeddedResource</c>. <c>spec/dependency-policy.json</c> declares them in its
/// <c>vendoredAssets</c> section instead, and the SBOM step merges that declaration's rows into the
/// build's bill of materials — reading the SHA-256 out of
/// <c>src/Rendlio.Text/Assets/manifest.json</c> rather than recomputing it. This file is what makes
/// that hash worth reading: it is the only place the record is checked against the bytes, so what it
/// has to make impossible is a manifest that is merely *plausible*.
/// </para>
/// <para>
/// It does that in both directions, the way <c>FuzzSeedProvenanceTests</c> does for the fuzz
/// corpora: every row is hashed against the bytes it names, and the assembly's resource set is
/// compared against the row set. Re-vendoring a face without touching its row is red; editing a
/// row without the file is red; a stray <c>.ttf</c> that no row claims is red.
/// </para>
/// </summary>
public sealed class BundledAssetsTests
{
    /// <summary>The manifest's own resource name, spelled by the <c>LogicalName</c> in the csproj.</summary>
    private const string ManifestResource = "Rendlio.Text.Assets.manifest.json";

    /// <summary>The marker line every SIL OFL 1.1 text carries, verbatim.</summary>
    private const string OflVersionLine = "SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007";

    /// <summary>The one SPDX identifier FS-06 §2 admits for the bundled families.</summary>
    private const string Spdx = "OFL-1.1";

    /// <summary>
    /// The directory FS-06 §2 says the licence texts ship in, beside the binary.
    /// </summary>
    private const string LicensesDirectory = "licenses";

    private static readonly Assembly TextAssembly = typeof(BundledFonts).Assembly;

    /// <summary>
    /// The manifest's <c>components</c> array, detached from its <see cref="JsonDocument"/> with
    /// <see cref="JsonElement.Clone"/> so the rows outlive the parse.
    /// </summary>
    private static readonly ImmutableArray<JsonElement> Rows = ReadRows();

    /// <summary>
    /// FS-06 §2's table, as data: two families × four faces, and nothing else. Written out rather
    /// than derived from the manifest, because a test that asks the manifest what it should contain
    /// cannot catch a manifest that is missing a face.
    /// </summary>
    public static TheoryData<string, bool, bool> Fs06Section2Faces() => new()
    {
        { "Carlito", false, false },
        { "Carlito", true, false },
        { "Carlito", false, true },
        { "Carlito", true, true },
        { "Caladea", false, false },
        { "Caladea", true, false },
        { "Caladea", false, true },
        { "Caladea", true, true },
    };

    /// <summary>Every resource name the manifest claims, one per vendored file.</summary>
    public static TheoryData<string> VendoredResources()
    {
        TheoryData<string> data = new();
        foreach (JsonElement row in Rows)
        {
            data.Add(Str(row, "resource"));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(VendoredResources))]
    public void Every_manifest_row_hashes_to_the_bytes_it_names(string resource)
    {
        // The load-bearing assertion of the whole file. Everything else in the manifest — the
        // upstream commit, the SPDX id, the copyright line — is a claim about a specific sequence
        // of bytes, and is worth exactly as much as the guarantee that those are still the bytes
        // in the assembly.
        JsonElement row = Row(resource);
        byte[] bytes = Resource(resource);

        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant().ShouldBe(
            Str(row, "sha256"),
            customMessage:
                $"'{resource}' does not hash to the sha256 its Assets/manifest.json row claims. "
                + "Either the file was re-vendored without updating the row, or the row was "
                + "edited without the file. Both make the manifest — which is currently the only "
                + "bill of materials these binaries appear in — untrue.");

        bytes.Length.ShouldBe(
            Int(row, "sizeBytes"),
            customMessage: $"'{resource}' is {bytes.Length} bytes; its manifest row says {Int(row, "sizeBytes")}.");
    }

    [Fact]
    public void The_assembly_embeds_exactly_the_files_the_manifest_lists()
    {
        // The other direction, and the one a hash-per-row check cannot reach: a face embedded but
        // never recorded ships unlicensed-as-far-as-anyone-can-tell, and a row whose file the
        // build dropped is a manifest describing something that is not there. The csproj globs
        // Assets\Fonts\*.ttf, so "someone added a file" is a real way for the first to happen.
        ImmutableSortedSet<string> embedded = [.. TextAssembly.GetManifestResourceNames()];
        ImmutableSortedSet<string> expected =
            [ManifestResource, .. Rows.Select(row => Str(row, "resource"))];

        embedded.ShouldBe(
            expected,
            customMessage:
                "Rendlio.Text's embedded resources and Assets/manifest.json's rows have diverged. "
                + $"Only in the assembly: [{string.Join(", ", embedded.Except(expected))}]. "
                + $"Only in the manifest: [{string.Join(", ", expected.Except(embedded))}].");
    }

    [Theory]
    [MemberData(nameof(Fs06Section2Faces))]
    public void The_bundled_set_is_the_eight_faces_FS06_section_2_names(string family, bool bold, bool italic)
    {
        // FS-06 §2 is a two-row table: Carlito and Caladea, "Regular, Bold, Italic, BoldItalic"
        // each. FS-06 §3 then maps six requested families onto those eight faces, and §1 step 6
        // makes Carlito Regular the last resort — so a missing face is not a gap, it is a
        // resolution step with nothing to resolve to.
        BundledFonts.Faces.Count(face => face.Family == family && face.Bold == bold && face.Italic == italic)
            .ShouldBe(
                1,
                customMessage:
                    $"BundledFonts.Faces does not hold exactly one {family} "
                    + $"{(bold ? "Bold" : "Regular")}{(italic ? " Italic" : string.Empty)} face.");
    }

    [Fact]
    public void The_bundled_set_holds_nothing_beyond_those_eight()
    {
        // The M1 plan §4 boundary, as an assertion: no CJK face (Noto Sans CJK alone is an order
        // of magnitude larger than everything vendored here) and no Liberation Sans/Serif, whose
        // bundling is FS-06 OPEN-1 — an M4 evaluation, not something to arrive by accident.
        BundledFonts.Faces.Count.ShouldBe(8);
        BundledFonts.Faces.Select(face => face.Family).Distinct().OrderBy(name => name, StringComparer.Ordinal)
            .ShouldBe(["Caladea", "Carlito"]);
    }

    [Fact]
    public void Faces_enumerate_in_the_manifest_order()
    {
        // FS-00 §3 R4 makes the IR a function of the input bytes and the options alone, and IR
        // font ids are assigned in first-use order (FS-08 §3) over whatever sequence resolution
        // walks. An accessor whose order came from a hash-set iteration would put machine state
        // into that numbering.
        BundledFonts.Faces
            .Select(face => $"{face.Family}|{face.Bold}|{face.Italic}|{face.Sha256}")
            .ShouldBe(
                Rows.Where(row => Str(row, "kind") == "font")
                    .Select(row => $"{Str(row, "family")}|{Bool(row, "bold")}|{Bool(row, "italic")}|{Str(row, "sha256")}"),
                customMessage: "BundledFonts.Faces is not the manifest's font rows, in the manifest's order.");
    }

    [Fact]
    public void Licences_enumerate_in_the_manifest_order_one_per_family()
    {
        BundledFonts.Licences
            .Select(licence => $"{licence.Family}|{licence.FileName}|{licence.Copyright}")
            .ShouldBe(
                Rows.Where(row => Str(row, "kind") == "licence")
                    .Select(row => $"{Str(row, "family")}|{Leaf(Str(row, "file"))}|{Str(row, "copyright")}"));

        // FS-06 §2: "the full OFL 1.1 texts (one per family, with copyright headers)".
        BundledFonts.Licences.Select(licence => licence.Family).ShouldBe(["Carlito", "Caladea"]);
    }

    [Fact]
    public void Every_vendored_file_is_recorded_as_OFL_1_1()
    {
        // FS-06 §2 states SIL OFL 1.1 for both families normatively. The trap this guards is
        // Caladea's: it shipped originally in the ChromeOS `crosextra` package under Apache-2.0,
        // that release is still widely mirrored, and re-vendoring from a mirror would swap the
        // licence without changing a single visible thing about the font.
        foreach (JsonElement row in Rows)
        {
            Str(row, "licence").ShouldBe(
                Spdx,
                customMessage:
                    $"'{Str(row, "file")}' is recorded as '{Str(row, "licence")}'. FS-06 §2 says "
                    + "SIL OFL 1.1 for both bundled families; a divergent licence is a decision "
                    + "for the FS, not for a manifest row.");
        }
    }

    [Fact]
    public void Each_licence_text_is_the_OFL_1_1_and_carries_its_families_copyright()
    {
        // The SPDX id above is a label someone typed. This is the text itself — the thing the OFL
        // actually requires a redistributor to keep with the fonts, and the thing an auditor reads.
        foreach (BundledLicence licence in BundledFonts.Licences)
        {
            string text = licence.ReadText();

            text.ShouldContain(
                OflVersionLine,
                customMessage:
                    $"{licence.FileName} is not the SIL OFL 1.1 text. FS-06 §2 requires the full "
                    + "licence, version 1.1, to ship in every distribution.");

            text.ShouldStartWith(
                licence.Copyright,
                customMessage:
                    $"{licence.FileName} does not open with the copyright line its manifest row "
                    + "records, so an attribution notice assembled from the manifest would credit "
                    + "someone the licence text does not.");
        }
    }

    [Fact]
    public void The_licence_texts_ship_beside_the_assembly()
    {
        // FS-06 §2's file-shaped obligation: the texts "ship inside every distribution". The
        // NuGet and Docker spellings are M2 PKG items; this is the build-output one, and it is
        // the one an MSBuild edit can silently drop — the fonts would still be embedded, the
        // engine would still render, and only the licence would have gone missing.
        foreach (BundledLicence licence in BundledFonts.Licences)
        {
            string shipped = Path.Combine(AppContext.BaseDirectory, LicensesDirectory, licence.FileName);

            File.Exists(shipped).ShouldBeTrue(
                customMessage:
                    $"'{LicensesDirectory}/{licence.FileName}' is not in the build output. FS-06 §2 "
                    + "ships the full OFL text with the binary, and Rendlio.Text's csproj copies it "
                    + "there for every project that references it.");

            File.ReadAllBytes(shipped).ShouldBe(
                Encoding.UTF8.GetBytes(licence.ReadText()),
                customMessage:
                    $"The shipped '{licence.FileName}' differs from the copy embedded in "
                    + "Rendlio.Text, so a reader of one is not reading the other.");
        }
    }

    [Theory]
    [MemberData(nameof(Fs06Section2Faces))]
    public void Every_face_parses_as_a_typeface_that_names_its_family(string family, bool bold, bool italic)
    {
        // The sanity check FS-06 §2 owes the children that come after it: eight files that hash
        // correctly could still be eight files a font engine cannot open. Only that — the full
        // `name`-table match of FS-06 §1 (IDs 16 then 1, Unicode case-fold, trimmed) belongs to
        // the resolution child, and asserting a second version of it here would create a second
        // answer to the question §1 owns.
        BundledFontFace face = BundledFonts.Faces.Single(
            candidate => candidate.Family == family && candidate.Bold == bold && candidate.Italic == italic);

        using MemoryStream stream = new(face.ReadBytes(), writable: false);
        using var typeface = SKTypeface.FromStream(stream);

        typeface.ShouldNotBeNull(
            customMessage: $"SkiaSharp could not open the bundled {family} face '{face.ResourceName}'.");

        typeface.FamilyName.ShouldBe(
            family,
            customMessage:
                $"'{face.ResourceName}' names itself '{typeface.FamilyName}' but the manifest files "
                + $"it under '{family}'. FS-06 §1 matches a request against the font's own name "
                + "table, so the manifest's family has to be the font's.");
    }

    [Fact]
    public void Reading_a_face_yields_a_fresh_array_every_time()
    {
        // ResolvedFont.FontBytes is byte[], which is mutable, and a resolved font is memoised for
        // the length of a conversion. Handing every caller one shared instance would let a
        // conversion alter the font that every later conversion in the process sees — a
        // determinism failure (FS-00 §3 R4) with no visible cause.
        BundledFontFace face = BundledFonts.Faces[0];

        byte[] first = face.ReadBytes();
        byte[] second = face.ReadBytes();

        first.ShouldNotBeSameAs(second);
        first.ShouldBe(second);
    }

    [Fact]
    public void Every_face_carries_the_lowercase_hex_digest_the_IR_expects()
    {
        // This value travels unchanged into ResolvedFont.SourceSha256, then into IR
        // fonts[].sourceSha256 (FS-08 §3, "lowercase hex"), and is one of the two operands of the
        // FS-06 §11.5 subset tag. An uppercase digest would serialize an IR that differs from
        // another machine's over nothing but case.
        foreach (BundledFontFace face in BundledFonts.Faces)
        {
            face.Sha256.Length.ShouldBe(64);
            face.Sha256.ShouldBe(face.Sha256.ToLowerInvariant());
            face.SpdxLicenceId.ShouldBe(Spdx);
            face.Version.ShouldNotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public void Every_row_pins_the_upstream_commit_it_was_taken_from()
    {
        // A manifest without a commit says "from Google Fonts", which is not a provenance record:
        // google/fonts moves daily, and the same path serves different bytes on different days.
        // The blob SHA-1 is the other half — it ties the bytes to upstream's own history, which a
        // SHA-256 of our copy cannot do (docs/adr/011-bundled-fonts-carlito-caladea.md).
        foreach (JsonElement row in Rows)
        {
            Str(row, "upstreamUrl").ShouldBe("https://github.com/google/fonts");
            Str(row, "upstreamCommit").Length.ShouldBe(40);
            Str(row, "upstreamBlobSha1").Length.ShouldBe(40);
            Str(row, "upstreamPath").ShouldStartWith("ofl/");
            Str(row, "supplier").ShouldNotBeNullOrWhiteSpace();
            Str(row, "originator").ShouldNotBeNullOrWhiteSpace();
            Str(row, "retrieved").ShouldNotBeNullOrWhiteSpace();
        }

        // One retrieval, one commit: rows taken from two commits would make "the vendored set"
        // a thing that never existed upstream at any single moment.
        Rows.Select(row => Str(row, "upstreamCommit")).Distinct(StringComparer.Ordinal).Count().ShouldBe(1);
    }

    private static ImmutableArray<JsonElement> ReadRows()
    {
        using var document = JsonDocument.Parse(Resource(ManifestResource));
        return [.. document.RootElement.GetProperty("components").EnumerateArray().Select(row => row.Clone())];
    }

    private static byte[] Resource(string name)
    {
        using Stream stream = TextAssembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Rendlio.Text embeds no resource named '{name}'.");

        byte[] buffer = new byte[stream.Length];
        stream.ReadExactly(buffer);
        return buffer;
    }

    private static JsonElement Row(string resource) =>
        Rows.Single(row => Str(row, "resource") == resource);

    private static string Str(JsonElement row, string name) => row.GetProperty(name).GetString()!;

    private static bool Bool(JsonElement row, string name) => row.GetProperty(name).GetBoolean();

    private static int Int(JsonElement row, string name) => row.GetProperty(name).GetInt32();

    private static string Leaf(string path) => path[(path.LastIndexOf('/') + 1)..];
}
