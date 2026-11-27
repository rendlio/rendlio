using System.Collections.Immutable;

namespace Rendlio.Text;

/// <summary>
/// One of the twenty-six faces FS-06 §2 bundles, in one of the styles Excel can ask for.
/// Instances come from <see cref="BundledFonts.Faces"/>; there is no other way to make one,
/// because the set is fixed by <c>src/Rendlio.Text/Assets/manifest.json</c> and a twenty-seventh
/// face would be a vendoring decision, not a call site.
/// </summary>
/// <remarks>
/// The metadata below is provenance, read from that manifest — it is not parsed out of the font.
/// FS-06 §1's family matching (OpenType <c>name</c> IDs 16 then 1, Unicode case-fold, trimmed) is
/// the resolver's, and reading the <c>name</c> table here would put a second, quieter answer to
/// the same question in the same assembly.
/// </remarks>
public sealed record BundledFontFace
{
    internal BundledFontFace(
        string family,
        bool bold,
        bool italic,
        string version,
        string spdxLicenceId,
        string licenceFileName,
        string sha256,
        string resourceName)
    {
        Family = family;
        Bold = bold;
        Italic = italic;
        Version = version;
        SpdxLicenceId = spdxLicenceId;
        LicenceFileName = licenceFileName;
        Sha256 = sha256;
        ResourceName = resourceName;
    }

    /// <summary>
    /// The family as the font itself names it — <c>"Carlito"</c>, <c>"Liberation Mono"</c>,
    /// <c>"Selawik"</c> and so on, one of FS-06 §2's seven.
    /// </summary>
    public string Family { get; }

    /// <summary>True for the Bold and BoldItalic faces.</summary>
    public bool Bold { get; }

    /// <summary>True for the Italic and BoldItalic faces.</summary>
    public bool Italic { get; }

    /// <summary>
    /// The upstream release, from the font's <c>name</c> ID 5 at vendoring time — <c>"1.104"</c>
    /// for Carlito, <c>"2.1.5"</c> for the three Liberation families. Recorded for the bill of
    /// materials (<c>docs/adr/011-bundled-fonts-carlito-caladea.md</c>,
    /// <c>docs/adr/018-bundled-metric-substitutes.md</c>), not consulted at render time.
    /// </summary>
    public string Version { get; }

    /// <summary>
    /// The SPDX identifier of the licence this face ships under — <c>"OFL-1.1"</c> for all
    /// twenty-six (FS-06 §2). The matching full text is <see cref="LicenceFileName"/>.
    /// </summary>
    public string SpdxLicenceId { get; }

    /// <summary>
    /// The file name of the <see cref="BundledLicence"/> that licenses this face, e.g.
    /// <c>"Liberation-OFL.txt"</c>.
    /// </summary>
    /// <remarks>
    /// Carried rather than derived from <see cref="Family"/>, because the two are not the same
    /// question and stopped coinciding with ADR-018: the three Liberation families are one upstream
    /// project publishing one <c>LICENSE</c>, so <c>Liberation Mono</c>'s text is filed under
    /// <c>Liberation</c>. A caller matching on <see cref="Family"/> would find nothing for twelve
    /// of the twenty-six faces.
    /// </remarks>
    public string LicenceFileName { get; }

    /// <summary>
    /// Lowercase hex SHA-256 of the bytes <see cref="ReadBytes"/> returns. This is the value that
    /// travels as <c>ResolvedFont.SourceSha256</c> and then as IR <c>fonts[].sourceSha256</c>
    /// (FS-08 §3), and one of the two operands of the FS-06 §11.5 subset tag — so it is pinned to
    /// the bytes by a test, in both directions, rather than merely asserted here.
    /// </summary>
    public string Sha256 { get; }

    /// <summary>The manifest-resource name the bytes live under in this assembly.</summary>
    public string ResourceName { get; }

    /// <summary>
    /// Reads the complete font file out of the assembly.
    /// </summary>
    /// <returns>
    /// A fresh array on every call. The bytes reach the caller as <c>byte[]</c> — the shape
    /// <c>ResolvedFont.FontBytes</c> declares — and an array is mutable, so handing out one shared
    /// instance would let a conversion alter the font every later conversion in the process sees.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The resource is missing from the assembly, which means the build dropped an
    /// <c>EmbeddedResource</c> the manifest still lists.
    /// </exception>
    public byte[] ReadBytes() => BundledAssets.ReadResource(ResourceName);
}

/// <summary>
/// The full licence text of one bundled component (FS-06 §2), carrying its copyright header,
/// because that is what the SIL OFL 1.1 asks a redistributor to keep with the fonts. Five texts for
/// seven families: Liberation publishes one <c>LICENSE</c> for its three.
/// </summary>
/// <remarks>
/// These texts ship in every distribution — NuGet package <c>licenses/</c>, Docker image
/// <c>/opt/rendlio/licenses/</c>, CLI archive <c>licenses/</c> (FS-06 §2). They are
/// deliberately <b>not</b> written into produced PDFs: the OFL requires no notice in a document
/// that embeds the fonts, and Rendlio does not rename them, so the Reserved Font Name rules are
/// never triggered.
/// </remarks>
public sealed record BundledLicence
{
    internal BundledLicence(
        string family,
        string spdxLicenceId,
        string fileName,
        string copyright,
        string resourceName)
    {
        Family = family;
        SpdxLicenceId = spdxLicenceId;
        FileName = fileName;
        Copyright = copyright;
        ResourceName = resourceName;
    }

    /// <summary>
    /// The component this text licenses — <c>"Carlito"</c>, <c>"Liberation"</c> and so on. A
    /// component, not a face's family: one Liberation text covers Liberation Sans, Serif and Mono,
    /// which is why a face points at its text by <see cref="BundledFontFace.LicenceFileName"/>.
    /// </summary>
    public string Family { get; }

    /// <summary>The SPDX identifier — <c>"OFL-1.1"</c>.</summary>
    public string SpdxLicenceId { get; }

    /// <summary>
    /// The file name this text ships under in a distribution's <c>licenses/</c> directory, e.g.
    /// <c>"Carlito-OFL.txt"</c>. Upstream calls both files <c>OFL.txt</c>; they are qualified by
    /// component here because they all land in one flat directory.
    /// </summary>
    public string FileName { get; }

    /// <summary>
    /// The copyright line from the head of the text, repeated as data so an attribution notice can
    /// be assembled without parsing the licence.
    /// </summary>
    public string Copyright { get; }

    /// <summary>The manifest-resource name the text lives under in this assembly.</summary>
    public string ResourceName { get; }

    /// <summary>
    /// Reads the licence text out of the assembly, decoded as UTF-8 with its line endings
    /// unchanged.
    /// </summary>
    /// <returns>The full SIL OFL 1.1 text, copyright header included.</returns>
    /// <exception cref="InvalidOperationException">The resource is missing from the assembly.</exception>
    public string ReadText() => BundledAssets.ReadResourceText(ResourceName);
}

/// <summary>
/// The FS-06 §2 bundled font set: twenty-six faces across seven families, plus five SIL OFL 1.1
/// texts. Step 3 of the FS-06 §1 resolution order, the FS-06 §3 substitution table's targets, step
/// 5b's three family-class targets, and — as Carlito Regular — step 6's last resort.
/// </summary>
/// <remarks>
/// <para>
/// Everything here comes out of the assembly's own manifest resources. Nothing reads the
/// filesystem, so the bundled set is identical on every machine and survives a single-file or
/// self-contained publish intact; that is what makes FS-06 §1 step 2's default-off decision, and
/// FS-12 §12.4's "bundled fonts only" sandbox, mean something.
/// </para>
/// <para>
/// There is deliberately no lookup by family here — no <c>Find(family, bold, italic)</c>. FS-06 §1
/// states exactly one family-matching rule (OpenType <c>name</c> IDs 16 then 1, Unicode case-fold,
/// trimmed, with a Regular → Bold → Italic → BoldItalic style-preference fallback that raises
/// W5009), and it applies to all three of steps 1–3 alike. A convenience matcher here would be a
/// second rule for the bundled third of that, in a type whose job is to hold the assets — and with
/// Selawik's missing italic that rule now has a case to decide, which makes a second answer to it
/// worse than it was when every bundled family shipped all four styles.
/// </para>
/// </remarks>
public static class BundledFonts
{
    /// <summary>
    /// The twenty-six faces, in the fixed order the manifest lists them: each family's Regular,
    /// Bold, Italic and BoldItalic in turn — Carlito, Caladea, Liberation Sans, Liberation Serif,
    /// Liberation Mono, Selawik (Regular and Bold only, which is all upstream ships) and Gelasio.
    /// </summary>
    /// <remarks>
    /// The order is part of the contract, not an artefact of enumeration — FS-00 §3 R4 makes the
    /// IR a function of the input bytes and the options alone, and IR font ids are assigned in
    /// first-use order over whatever sequence resolution walks. Backed by an
    /// <see cref="ImmutableArray{T}"/> rather than an array handed out as
    /// <see cref="IReadOnlyList{T}"/>, which a caller can cast back and rewrite.
    /// </remarks>
    public static IReadOnlyList<BundledFontFace> Faces => BundledAssets.Faces;

    /// <summary>
    /// The licence texts, one per component, in the same order as <see cref="Faces"/>: Carlito,
    /// Caladea, Liberation, Selawik, Gelasio. Five rather than seven, because the three Liberation
    /// families share one.
    /// </summary>
    public static IReadOnlyList<BundledLicence> Licences => BundledAssets.Licences;
}
