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

    /// <summary>FS-06 §2's Family column, in the order the FS prints it.</summary>
    private static readonly string[] Fs06Section2Families =
    [
        "Carlito",
        "Caladea",
        "Liberation Sans",
        "Liberation Serif",
        "Liberation Mono",
        "Selawik",
        "Gelasio",
    ];

    /// <summary>The four styles every family but Selawik ships.</summary>
    private static readonly (bool Bold, bool Italic)[] FourStyles =
        [(false, false), (true, false), (false, true), (true, true)];

    /// <summary>Selawik's Faces column: an upright weight pair, and no italic (ADR-018).</summary>
    private static readonly (bool Bold, bool Italic)[] UprightPair = [(false, false), (true, false)];

    /// <summary>FS-06 §2's Faces column for one family.</summary>
    /// <param name="family">The family.</param>
    /// <returns>The styles §2 says it ships.</returns>
    private static (bool Bold, bool Italic)[] Fs06Section2Styles(string family) =>
        string.Equals(family, "Selawik", StringComparison.Ordinal) ? UprightPair : FourStyles;

    /// <summary>
    /// FS-06 §2's table, as data: six families × four faces plus Selawik's upright pair, and
    /// nothing else. Written out rather than derived from the manifest, because a test that asks
    /// the manifest what it should contain cannot catch a manifest that is missing a face.
    /// </summary>
    /// <remarks>
    /// <b>Selawik's two rows are the shape of the table, not an omission.</b> Upstream publishes an
    /// upright weight family and no italic (ADR-018), and §2's Faces column says "Regular, Bold"
    /// for it alone. Writing the four out anyway and letting two fail would be asserting a bundle
    /// this project does not have; the italic request's real behaviour — §1's style-preference
    /// order, W5009, and the substitute's name in the warning — is
    /// <c>TXT/resolve-selawik-gelasio</c>'s.
    /// </remarks>
    public static TheoryData<string, bool, bool> Fs06Section2Faces()
    {
        TheoryData<string, bool, bool> data = new();
        foreach (string family in Fs06Section2Families)
        {
            foreach ((bool bold, bool italic) in Fs06Section2Styles(family))
            {
                data.Add(family, bold, italic);
            }
        }

        return data;
    }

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
    public void The_bundled_set_is_the_faces_FS06_section_2_names(string family, bool bold, bool italic)
    {
        // FS-06 §2 is a seven-row table: four styles apiece except Selawik's upright pair. FS-06 §3
        // then maps eleven requested families onto those twenty-six faces, §1 step 5b points its
        // three classes at three of them, and §1 step 6 makes Carlito Regular the last resort — so
        // a missing face is not a gap, it is a resolution step with nothing to resolve to.
        BundledFonts.Faces.Count(face => face.Family == family && face.Bold == bold && face.Italic == italic)
            .ShouldBe(
                1,
                customMessage:
                    $"BundledFonts.Faces does not hold exactly one {family} "
                    + $"{(bold ? "Bold" : "Regular")}{(italic ? " Italic" : string.Empty)} face.");
    }

    [Fact]
    public void The_bundled_set_holds_nothing_beyond_the_faces_FS06_section_2_names()
    {
        // The boundary as an assertion. What it forbids is no longer "no Liberation" — ADR-018
        // bundled it, and OPEN-1 with it — but the boundary itself did not move: still no CJK face
        // (Noto Sans CJK alone is an order of magnitude larger than all twenty-six of these), and
        // still nothing that arrives by accident. The csproj globs Assets\Fonts\*.ttf, so a face
        // dropped into that directory ships without an ADR, a licence check or a policy entry
        // unless a count here says otherwise.
        BundledFonts.Faces.Count.ShouldBe(26);
        BundledFonts.Faces.Select(face => face.Family).Distinct().OrderBy(name => name, StringComparer.Ordinal)
            .ShouldBe(
            [
                "Caladea",
                "Carlito",
                "Gelasio",
                "Liberation Mono",
                "Liberation Sans",
                "Liberation Serif",
                "Selawik",
            ]);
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

        // FS-06 §2: "the full OFL 1.1 texts (one per family, with copyright headers)". Five texts
        // for seven families, because the three Liberation families are one upstream project that
        // publishes one LICENSE — so the licence row's `family` is the component's name and not any
        // one face's, which is exactly why BundledFontFace carries LicenceFileName rather than
        // leaving a reader to match on Family.
        BundledFonts.Licences.Select(licence => licence.Family)
            .ShouldBe(["Carlito", "Caladea", "Liberation", "Selawik", "Gelasio"]);
    }

    [Fact]
    public void Every_vendored_file_is_recorded_as_OFL_1_1()
    {
        // FS-06 §2 states SIL OFL 1.1 for every family normatively, and two of them carry a trap
        // of exactly the same shape. Caladea shipped originally in the ChromeOS `crosextra` package
        // under Apache-2.0 and Liberation 1.x shipped under the GPL with a font exception; both of
        // those releases are still widely mirrored, and re-vendoring either from a mirror would
        // swap the licence without changing a single visible thing about the font.
        foreach (JsonElement row in Rows)
        {
            Str(row, "licence").ShouldBe(
                Spdx,
                customMessage:
                    $"'{Str(row, "file")}' is recorded as '{Str(row, "licence")}'. FS-06 §2 says "
                    + "SIL OFL 1.1 for every bundled family; a divergent licence is a decision "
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

    [Theory]
    [MemberData(nameof(VendoredComponents))]
    public void Every_row_pins_the_provenance_its_upstream_makes_checkable(string component)
    {
        // A manifest without a pin says "from Google Fonts", which is not a provenance record: an
        // upstream moves, and the same path serves different bytes on different days. There are two
        // shapes a pin can take, because there are two ways these upstreams publish, and each row
        // must carry exactly one of them (ADR-018 §Provenance):
        //
        //   commit + blob SHA-1   — the file is a repository blob, so the SHA-1 ties our bytes to
        //                           upstream's own history, which a SHA-256 of our copy cannot do
        //                           (ADR-011: Carlito, Caladea, Gelasio, Selawik's licence text);
        //   release + archive     — the file has no blob of its own, so the pin is the published
        //     + archive SHA-256     tarball or zip and the path inside it (ADR-018: Liberation, and
        //                           Selawik's faces).
        //
        // "Exactly one" is asserted rather than "at least one": a row carrying both would have two
        // answers to where its bytes came from, and nothing would say which one a re-vendoring is
        // supposed to move.
        JsonElement[] rows = [.. Rows.Where(row => Str(row, "name") == component)];
        rows.ShouldNotBeEmpty(component);

        foreach (JsonElement row in rows)
        {
            string file = Str(row, "file");
            bool byCommit = Has(row, "upstreamCommit");
            bool byArchive = Has(row, "upstreamArchive");

            (byCommit ^ byArchive).ShouldBeTrue(
                customMessage:
                    $"'{file}' pins {(byCommit ? "a commit" : "no commit")} and "
                    + $"{(byArchive ? "an archive" : "no archive")}. Exactly one of the two shapes, "
                    + "or the row does not say where its bytes came from.");

            if (byCommit)
            {
                Str(row, "upstreamCommit").Length.ShouldBe(40, file);
                Str(row, "upstreamBlobSha1").Length.ShouldBe(40, file);
            }
            else
            {
                Str(row, "upstreamRelease").ShouldNotBeNullOrWhiteSpace(file);
                Str(row, "upstreamArchive").ShouldStartWith("https://", Case.Sensitive, file);
                Str(row, "upstreamArchiveSha256").Length.ShouldBe(64, file);
                Has(row, "upstreamBlobSha1").ShouldBeFalse(
                    customMessage: $"'{file}' comes from an archive, whose files have no blob SHA-1.");
            }

            Str(row, "upstreamUrl").ShouldStartWith("https://github.com/", Case.Sensitive, file);
            Str(row, "upstreamPath").ShouldNotBeNullOrWhiteSpace(file);
            Str(row, "supplier").ShouldNotBeNullOrWhiteSpace(file);
            Str(row, "originator").ShouldNotBeNullOrWhiteSpace(file);
            Str(row, "retrieved").ShouldNotBeNullOrWhiteSpace(file);
        }

        // One retrieval per component: rows taken from two commits — or two archives — would make
        // "the vendored Liberation" a thing that never existed upstream at any single moment. Per
        // component rather than across the manifest, which is what changed when ADR-018 added four
        // more upstreams to ADR-011's one.
        rows.Select(row => Str(row, "upstreamUrl")).Distinct(StringComparer.Ordinal).Count()
            .ShouldBe(1, component);
        rows.Where(row => Has(row, "upstreamArchive"))
            .Select(row => Str(row, "upstreamArchiveSha256"))
            .Distinct(StringComparer.Ordinal)
            .Count()
            .ShouldBeLessThanOrEqualTo(1, component);
    }

    [Fact]
    public void Every_face_points_at_a_licence_text_the_manifest_also_carries()
    {
        // The face → licence link, which stopped being "the row with the same family" when ADR-018
        // vendored Liberation: three families, one upstream project, one LICENSE. A face whose
        // licenceFile named nothing would be a shipped binary whose terms are in no file this
        // package carries, which is the OFL obligation the whole manifest exists to discharge.
        ImmutableSortedSet<string> texts = [.. BundledFonts.Licences.Select(licence => licence.FileName)];

        foreach (BundledFontFace face in BundledFonts.Faces)
        {
            texts.ShouldContain(
                face.LicenceFileName,
                customMessage:
                    $"'{face.ResourceName}' is licensed by '{face.LicenceFileName}', which is not "
                    + "one of the texts BundledFonts.Licences carries.");
        }

        // And the reverse: five texts, every one of them claimed by at least one face, so a licence
        // whose family stopped being bundled does not sit in the package unnoticed.
        BundledFonts.Faces.Select(face => face.LicenceFileName).Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ShouldBe(texts);
    }

    /// <summary>Every component the manifest names, once — the id its policy entry carries.</summary>
    /// <returns>One row per component.</returns>
    public static TheoryData<string> VendoredComponents()
    {
        TheoryData<string> data = new();
        foreach (string component in Rows.Select(row => Str(row, "name")).Distinct(StringComparer.Ordinal))
        {
            data.Add(component);
        }

        return data;
    }

    private static bool Has(JsonElement row, string name) =>
        row.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == JsonValueKind.String
        && value.GetString()!.Length > 0;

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
