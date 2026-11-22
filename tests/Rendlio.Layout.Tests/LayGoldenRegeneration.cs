namespace Rendlio.Layout.Tests;

/// <summary>
/// Writes the <c>expected.ir.json</c> of every <c>spec/fixtures/LAY/</c> fixture that
/// <see cref="LayGoldenTests"/> requires one of, whatever generator — if any — owns its
/// <c>input.xlsx</c>.
/// </summary>
/// <remarks>
/// <para>
/// It writes nothing unless <c>RENDLIO_WRITE_FIXTURES=1</c> is set, the same switch every
/// regeneration class in the tree takes.
/// <code>RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --no-build -f net10.0 --filter FullyQualifiedName~LayGoldenRegeneration</code>
/// then review the diff and commit. <b><c>-f net10.0</c> is not optional</b>: this project
/// multi-targets, and without it two test hosts write one file concurrently.
/// </para>
/// <para>
/// <b>It writes goldens and never a workbook, which is what makes it safe to point at every
/// fixture.</b> A fixture's <c>input.xlsx</c> is its own generator's, and for most LAY fixtures that
/// generator is in <c>Rendlio.Ooxml.Tests</c> — which references neither <c>Rendlio.Layout</c> nor
/// anything that could run the engine, so it writes the bytes and cannot write the golden of them.
/// That split is the whole reason this class exists on this side, and the reason it must not write
/// inputs: a second writer of one <c>input.xlsx</c>, in an assembly that does not hold that
/// fixture's declaration, is how two generators come to disagree about one file. So this one reads
/// whatever is committed and writes only the canonical IR of it, which is a function of those bytes.
/// Running it after the input's own generator is a no-op for the golden, because the IR is a
/// function of the bytes and the bytes did not move.
/// </para>
/// <para>
/// <b>The exemption list is FS-03's table, read through <see cref="LayGoldenTests"/>.</b> A fixture
/// the table marks <c>*(assertions)*</c> gets no golden here — writing one would redden that census's
/// second direction on the next run — and a fixture that has no row gets none either, because a
/// fixture the FS does not list is a finding rather than a file to write.
/// </para>
/// </remarks>
public sealed class LayGoldenRegeneration
{
    private const string OptIn = "RENDLIO_WRITE_FIXTURES";

    [Fact]
    public void Rewrites_every_required_LAY_golden_only_when_asked()
    {
        var required = (IEnumerable<object[]>)LayGoldenTests.Fixtures;
        List<string> fixtures = [.. required.Select(static row => (string)row[0])];

        fixtures.ShouldNotBeEmpty();

        if (!string.Equals(Environment.GetEnvironmentVariable(OptIn), "1", StringComparison.Ordinal))
        {
            foreach (string fixture in fixtures)
            {
                File.Exists(LayoutFixtureRun.InputPath(fixture)).ShouldBeTrue(fixture);
            }

            return;
        }

        foreach (string fixture in fixtures)
        {
            if (!LayGoldenTests.OwesAGolden(fixture))
            {
                continue;
            }

            File.WriteAllBytes(LayoutEngineRun.GoldenPath(fixture), LayoutEngineRun.Layout(fixture).Canonical);
        }
    }
}
