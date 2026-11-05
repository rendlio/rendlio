namespace Rendlio.CliConformance.Tests;

/// <summary>
/// The non-vacuity proof for <see cref="VersionAnnouncement.ShouldAnnounceSchemaMajor"/>. It runs
/// on the seam row, which every leg selects whatever row subset it takes (CONFORMANCE.md §5) — so
/// an assertion that had widened into a tautology would leave the one probe that says the binary
/// answers FS-10 §3 green against a binary that answers none of it.
/// </summary>
/// <remarks>
/// <para>Same method as <see cref="StandingAssertionsSelfTests"/>: a control that must pass, then
/// one case per way the contract can be broken, each of which must fail. The controls carry the
/// two spellings the two binaries really use, which is what makes this file — running on the
/// <em>stub</em> leg, the one CI runs on every PR — the standing check that the real CLI's
/// punctuation is still one the seam row accepts. Before it, that was a hand-run real leg or
/// nothing.</para>
/// <para>Synthetic streams rather than real invocations on purpose: what is under test is the
/// assertion, not either binary. The binaries' own conformity is the seam row's job, and it runs
/// them.</para>
/// </remarks>
[Trait("Row", "selftest")]
public sealed class VersionAnnouncementSelfTests
{
    /// <summary>The real CLI's shape — the banner, then a labelled row per field.</summary>
    private const string RealShape =
        "Rendlio Sheets 1.0.0 (1970-01-01, 0123456789abcdef)\n"
        + "irVersion: 1.0\n"
        + "reportSchemaVersion: 1.0\n";

    /// <summary>The stub's shape — the two fields appended to the banner line, space-separated.</summary>
    private const string StubShape =
        "rendlio 0.0.1-stub (2026-10-07, stub) irVersion 1.0 reportSchemaVersion 1.0\n";

    /// <summary>Both fields, in both spellings the two binaries under test really use.</summary>
    /// <param name="binary">Which binary's shape, named in the failure message.</param>
    /// <param name="stderr">The stream.</param>
    /// <param name="field">The FS-10 §3 field.</param>
    [Theory]
    [InlineData("real", RealShape, VersionAnnouncement.IrVersionField)]
    [InlineData("real", RealShape, VersionAnnouncement.ReportSchemaVersionField)]
    [InlineData("stub", StubShape, VersionAnnouncement.IrVersionField)]
    [InlineData("stub", StubShape, VersionAnnouncement.ReportSchemaVersionField)]
    public void Both_binaries_spellings_of_a_field_are_accepted(
        string binary,
        string stderr,
        string field)
    {
        // The control. Without it every rejection case below would also pass against an assertion
        // that rejected everything, which is the other way a seam probe stops meaning anything.
        Record.Exception(() => VersionAnnouncement.ShouldAnnounceSchemaMajor(stderr, field))
            .ShouldBeNull(
                $"The {binary} binary announces `{field}` at schema major "
                + $"{VersionAnnouncement.SchemaMajor} and the seam row rejected it. FS-10 §3 spells "
                + "no separator, so both spellings keep it.");
    }

    /// <summary>One case per way a binary can fail to announce a field.</summary>
    /// <param name="defect">What the stream gets wrong, named in the failure message.</param>
    /// <param name="stderr">The stream.</param>
    /// <param name="field">The FS-10 §3 field the stream fails to announce.</param>
    [Theory]
    // The failure this row is titled for: `version` answers, and one of §3's two fields is simply
    // not there. The old assertion read only `reportSchemaVersion`, so this exact stream — the real
    // CLI before RE-658 — passed the seam row.
    [InlineData(
        "the field is absent",
        "Rendlio Sheets 1.0.0 (1970-01-01, 0123456789abcdef)\nreportSchemaVersion: 1.0\n",
        VersionAnnouncement.IrVersionField)]
    // Neither field, which is what a binary that answers `version` with the banner alone writes.
    [InlineData(
        "no field at all",
        "Rendlio Sheets 1.0.0 (1970-01-01, 0123456789abcdef)\n",
        VersionAnnouncement.ReportSchemaVersionField)]
    // Nothing on the stream. A binary that printed nothing announced nothing.
    [InlineData("nothing was written", "", VersionAnnouncement.IrVersionField)]
    // The field is announced at a major this suite's validators are not written for. This is the
    // reason the assertion reads the number at all rather than just the name.
    [InlineData(
        "a different schema major",
        "irVersion: 2.0\nreportSchemaVersion: 1.0\n",
        VersionAnnouncement.IrVersionField)]
    // Named, and given no version. The `1.` of a NEIGHBOURING field must not satisfy it — which is
    // what a separator pattern loose enough to skip a word would do.
    [InlineData(
        "the field is named but carries no version",
        "irVersion: unknown\nreportSchemaVersion: 1.0\n",
        VersionAnnouncement.IrVersionField)]
    public void A_stream_that_does_not_announce_the_field_is_rejected(
        string defect,
        string stderr,
        string field)
    {
        Record.Exception(() => VersionAnnouncement.ShouldAnnounceSchemaMajor(stderr, field))
            .ShouldNotBeNull(
                $"The seam row accepted a `{Invocations.ProductSegment} version` stream where "
                + $"{defect}, so it is not evidence that the binary under test answers FS-10 §3.");
    }
}
