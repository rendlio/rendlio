namespace Rendlio.Text.Tests;

/// <summary>
/// The regeneration entry point for <c>spec/fixtures/TXT/*</c>, and the check that keeps the
/// committed bytes and <see cref="TextFixtures"/> in step.
/// </summary>
/// <remarks>
/// It writes nothing unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set, so an ordinary test run can
/// never rewrite a fixture underneath the assertions that read it — a self-updating oracle proves
/// nothing. Same switch, and the same reason, as
/// <c>Rendlio.Ooxml.Tests.FixtureRegeneration</c>; one variable rebuilds every generated fixture in
/// the tree.
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~TextFixtureRegeneration</code>
/// then review the diff, re-probe <c>spec/excel-verdicts.json</c> and commit the bytes.
/// </remarks>
public sealed class TextFixtureRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_the_TXT_fixtures_only_when_asked()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            foreach (string fixture in TextFixtures.All)
            {
                Directory.Exists(TextRepoPaths.Fixture(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in TextFixtures.All)
        {
            foreach ((string relative, byte[] bytes) in TextFixtures.Files(fixture))
            {
                string path = TextRepoPaths.FixtureFile(fixture, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
        }
    }

    /// <summary>
    /// The committed bytes are the generator's, byte for byte.
    /// </summary>
    /// <remarks>
    /// Without this the generator is a comment: the assertions read the committed files, so a
    /// change to <see cref="TextFixtures"/> that nobody regenerated would leave the two describing
    /// different fixtures and every test still green. It is also what makes the
    /// <c>spec/excel-verdicts.json</c> hash-pin reachable from here — that ledger says what desktop
    /// Excel does with these exact bytes, and only these.
    /// </remarks>
    [Fact]
    public void The_committed_bytes_are_what_the_generator_produces()
    {
        foreach (string fixture in TextFixtures.All)
        {
            foreach ((string relative, byte[] expected) in TextFixtures.Files(fixture))
            {
                string path = TextRepoPaths.FixtureFile(fixture, relative);
                File.Exists(path).ShouldBeTrue($"{fixture}/{relative}");
                File.ReadAllBytes(path).ShouldBe(expected, $"{fixture}/{relative}");
            }
        }
    }

    /// <summary>
    /// Every fixture directory carries the two files <c>gen-features</c> REG004 requires of a
    /// workbook fixture, and exactly the faces its generator declares — no more.
    /// </summary>
    /// <remarks>
    /// The "no more" half is what makes an empty <see cref="TextFixtures.Faces"/> a claim rather
    /// than an omission: the FS-06 §3 fixtures reach step 4 only because steps 1–3 all decline, and
    /// <c>TXT/shape-kern-liga</c> is about what the bundled set does with text, so a stray face
    /// under <c>fonts/</c> would quietly change what any of them exercises. Set equality carries
    /// the other direction too: a fixture that <em>should</em> ship a face cannot silently lose
    /// it either.
    /// </remarks>
    [Fact]
    public void Every_fixture_directory_is_complete()
    {
        foreach (string fixture in TextFixtures.All)
        {
            File.Exists(TextRepoPaths.FixtureFile(fixture, "input.xlsx")).ShouldBeTrue(fixture);
            File.Exists(TextRepoPaths.FixtureFile(fixture, "README.md")).ShouldBeTrue(fixture);

            IReadOnlyList<FixtureFace> faces = TextFixtures.Faces(fixture);
            foreach (FixtureFace face in faces)
            {
                File.Exists(TextRepoPaths.FixtureFile(fixture, TextFixtures.FontsDirectory + "/" + face.FileName))
                    .ShouldBeTrue($"{fixture}/{face.FileName}");
            }

            string directory = TextRepoPaths.FixtureFile(fixture, TextFixtures.FontsDirectory);
            string[] committed = Directory.Exists(directory) ? Directory.GetFiles(directory) : [];
            committed.Select(Path.GetFileName)
                .Order(StringComparer.Ordinal)
                .ShouldBe(faces.Select(static face => face.FileName).Order(StringComparer.Ordinal), fixture);
        }
    }
}
