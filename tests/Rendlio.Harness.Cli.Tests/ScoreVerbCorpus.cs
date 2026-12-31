using Rendlio.Tools.FontProfiles;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>The ids, tags and pairs of documents that the tests of <c>harness score</c> share.</summary>
internal static class ScoreVerbCorpus
{
    internal const string Profile = SyntheticRepo.DefaultProfile;

    /// <summary>
    /// The profile the rows driven against the <em>committed</em> configuration ask for.
    /// </summary>
    /// <remarks>
    /// <c>ms-fonts</c> rather than <see cref="Profile"/>: it is the profile the release threshold is
    /// read on (RUBRIC §12, Profile binding).
    /// </remarks>
    internal const string CommittedProfile = FontProfile.MsFonts;

    internal const string Id = "PUB-0001";

    /// <summary>The release the synthetic repository pins — RUBRIC §8's release under test.</summary>
    internal const string Release = SyntheticRepo.Release;

    /// <summary>
    /// A registered feature whose milestone is beyond <see cref="Release"/>, so a file tagged with
    /// it carries an obligation under RUBRIC §8.
    /// </summary>
    /// <remarks>
    /// Named rather than derived, and held against the committed registry by
    /// <see cref="ScoreVerbObligationTests.The_stretch_tag_these_rows_use_is_still_beyond_the_release_under_test"/> — a row
    /// that picked its own tag out of the registry would re-derive the rule it is testing. An M6 id,
    /// because the M1S chart ids move into M1 one family at a time: this was <c>F-CHT-area</c> until
    /// RE-1163 drew the area family and the control below fired, exactly as it is there to.
    /// </remarks>
    internal const string StretchTag = "F-CHT-stacked";

    /// <summary>
    /// A tag no registry entry declares, and so one with no milestone at all — FS-13 §1.3 rule 3's
    /// subject, and the input RUBRIC §8 cannot do without.
    /// </summary>
    /// <remarks>
    /// <c>BOGUS</c> is not one of the areas <c>RegistryAreas.FeatureIdReference()</c> alternates
    /// over, so this literal is invisible to REG001's reference scan and needs no
    /// <c>registry:ignore</c> line — which <c>docs/FEATURE-REGISTRY-TOOLING.md</c> §6.4 tells
    /// reviewers to read as a red flag in a <c>.cs</c> file anyway. Same literal, same reason, as
    /// <see cref="ConfidentialIsolationTests"/>' use of it against <c>coverage</c>.
    /// </remarks>
    internal const string BogusTag = "F-BOGUS-nope";

    /// <summary>
    /// A registered feature whose milestone is <c>OUT</c> — the other half of RUBRIC §8's selector,
    /// and the one no release can ever commit to.
    /// </summary>
    /// <remarks>
    /// <c>HonestFlagging.Beyond</c> adds <c>OUT</c> by name rather than by position, and
    /// <c>HonestFlaggingTests</c> proves that against a synthetic vocabulary;
    /// <see cref="ScoreVerbObligationTests"/> is what drives it through the committed
    /// <c>spec/features.yaml</c>, where the token has to be read off a real registry entry.
    /// </remarks>
    internal const string OutTag = "F-PARSE-macros";

    /// <summary>The two further corpus ids the multi-file rows write, ordinally after <see cref="Id"/>.</summary>
    internal const string SecondId = "PUB-0002";

    /// <inheritdoc cref="SecondId"/>
    internal const string ThirdId = "PUB-0003";

    /// <summary>A family a report lists as missing without declaring what it used instead.</summary>
    internal const string MissingFamily = "Aptos Narrow";

    // The two committed pairs this suite borrows two PDFs from are named on SyntheticRepo, which
    // copies them: this project compiles three of tests/Rendlio.Harness's files in and takes no
    // ProjectReference to it (see the csproj), so HarnessPairs is not reachable and the names are
    // spelled once here instead. HarnessFixtureManifestTests holds the tree against FS-13
    // §Fixtures, so a renamed row reddens there.
    internal const string IdenticalPair = SyntheticRepo.IdenticalPair;

    internal const string NumberTypoPair = SyntheticRepo.NumberTypoPair;

    /// <summary>
    /// A committed package with three `conditionalFormatting/@sqref` rectangles on one sheet — the
    /// workbook FS-13 §3 step 4 has something to probe on.
    /// </summary>
    internal const string CfWorkbook = "spec/fixtures/CF/dup-unique/input.xlsx";
}
