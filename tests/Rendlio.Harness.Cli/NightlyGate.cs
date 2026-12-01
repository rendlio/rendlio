using System.Globalization;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>One file's band under one profile, as a run measured it.</summary>
/// <param name="FileId">The corpus id.</param>
/// <param name="Profile">The FS-13 §2.5 profile it was measured under.</param>
/// <param name="Band">RUBRIC §6's letter.</param>
/// <param name="Criticals">How many CRITICAL findings RUBRIC §3.1 recorded.</param>
internal sealed record MeasuredBand(string FileId, string Profile, char Band, int Criticals);

/// <summary>
/// What FS-13 §4.2 rule 2's comparison concluded about one measured file.
/// </summary>
internal enum BandMovement
{
    /// <summary>The band and the CRITICAL count are the baseline's.</summary>
    Unchanged,

    /// <summary>The letter improved, or the CRITICAL count fell at the same letter (rule 4).</summary>
    Improved,

    /// <summary>The letter worsened, or a CRITICAL appeared that the baseline did not carry (rule 3).</summary>
    Regressed,

    /// <summary>The baseline holds no row for this file and profile at all.</summary>
    Introduced,

    /// <summary>
    /// The baseline holds a row measured under another rubric version. Not comparable, and
    /// deliberately not a regression: rule 2 keys the comparison on the rubric version, so a rubric
    /// bump re-opens every band rather than failing every file that moved under a new document.
    /// </summary>
    RubricChanged,
}

/// <summary>One row of the gate's verdict.</summary>
/// <param name="FileId">The corpus id.</param>
/// <param name="Profile">The FS-13 §2.5 profile.</param>
/// <param name="Band">The band this run measured.</param>
/// <param name="Criticals">The CRITICAL count this run measured.</param>
/// <param name="BaselineBand">The band the baseline recorded, or null when there is no comparable row.</param>
/// <param name="BaselineCriticals">The CRITICAL count the baseline recorded, or null.</param>
/// <param name="BaselineRubricVersion">
/// The rubric version the baseline row was measured under. Present even when
/// <see cref="BandMovement.RubricChanged"/> makes it non-comparable — that is the one case where the
/// value is the whole explanation.
/// </param>
/// <param name="Movement">What rule 2's comparison concluded.</param>
/// <param name="Waived">Whether a live waiver suppressed a regression on this row.</param>
internal sealed record GateRow(
    string FileId,
    string Profile,
    char Band,
    int Criticals,
    char? BaselineBand,
    int? BaselineCriticals,
    string? BaselineRubricVersion,
    BandMovement Movement,
    bool Waived);

/// <summary>Everything one gate evaluation concluded.</summary>
/// <param name="Rows">One row per measured file and profile, ordinal by that pair.</param>
/// <param name="Diagnostics">The HRN diagnostics, in row order.</param>
/// <param name="Baseline">
/// The baseline as rule 4 leaves it: improvements written through, new and re-rubriced rows added,
/// regressions untouched.
/// </param>
/// <param name="AsOf">The UTC day waiver expiry was measured against.</param>
internal sealed record GateResult(
    IReadOnlyList<GateRow> Rows,
    IReadOnlyList<HarnessDiagnostic> Diagnostics,
    BandBaselineDocument Baseline,
    DateOnly AsOf)
{
    /// <summary>Rows that regressed and were not waived — what fails the run and freezes merges.</summary>
    internal IReadOnlyList<GateRow> Regressions =>
        [.. Rows.Where(row => row.Movement == BandMovement.Regressed && !row.Waived)];

    /// <summary>Rows that regressed under a live waiver: reported, not fatal.</summary>
    internal IReadOnlyList<GateRow> WaivedRegressions =>
        [.. Rows.Where(row => row.Movement == BandMovement.Regressed && row.Waived)];

    /// <summary>Rows rule 4 improved.</summary>
    internal IReadOnlyList<GateRow> Improvements =>
        [.. Rows.Where(row => row.Movement == BandMovement.Improved)];

    /// <summary>Rows the baseline had never seen.</summary>
    internal IReadOnlyList<GateRow> Introduced =>
        [.. Rows.Where(row => row.Movement == BandMovement.Introduced)];

    /// <summary>Rows whose baseline was measured under another rubric and is therefore not comparable.</summary>
    internal IReadOnlyList<GateRow> RubricChanged =>
        [.. Rows.Where(row => row.Movement == BandMovement.RubricChanged)];

    /// <summary>Whether the baseline this result carries differs from the one it was given.</summary>
    internal bool BaselineMoved { get; init; }

    /// <summary>FS-13 §4.2 rule 3: an unwaived regression fails the run.</summary>
    internal bool Failed => Regressions.Count > 0;
}

/// <summary>
/// FS-13 §4.2's gate arithmetic: measured bands against <c>spec/corpus-baseline.json</c>, honouring
/// <c>spec/corpus-waivers.yaml</c>.
/// </summary>
/// <remarks>
/// <para><strong>It measures; it never redefines.</strong> The bands are RUBRIC §6's and are computed
/// by <see cref="RubricVerdict"/> from a file's own findings before this type sees them. What lives
/// here is rule 2's key, rule 3's regression test, rule 3's waiver clause and rule 4's ratchet — and
/// nothing else. A threshold invented here would be a rubric nobody signed.</para>
/// <para><strong>Pure, and given its day.</strong> No file is read and no clock is called: the
/// baseline, the waivers and the UTC day all arrive as arguments, which is what lets the whole of
/// §4.2 be tested on synthetic score sets. The one place a clock is read is
/// <see cref="SystemRunClock"/>, constructed at the verb.</para>
/// <para><strong>Why a regression does not move the baseline, waived or not.</strong> Rule 4 moves it
/// on improvements. A regression that ratcheted the baseline down would be a regression that failed
/// once and passed forever after — and a waived one that did so would turn a dated, signed
/// suspension into a permanent re-baseline the moment the waiver expired, which is the opposite of
/// what an expiry date is for.</para>
/// </remarks>
internal static class NightlyGate
{
    /// <summary>
    /// Applies FS-13 §4.2 rules 2-4 to one run's measurements.
    /// </summary>
    /// <param name="measured">Every band this run measured, over every profile it ran.</param>
    /// <param name="baseline">The committed baseline.</param>
    /// <param name="waivers">The committed waivers, live and expired alike.</param>
    /// <param name="rubricVersion">The rubric version this run's bands were computed under.</param>
    /// <param name="asOf">The UTC day the run executes on — what waiver expiry is measured against.</param>
    /// <returns>The verdict, the diagnostics and the baseline rule 4 leaves behind.</returns>
    /// <exception cref="ArgumentNullException">Any reference argument is null.</exception>
    internal static GateResult Evaluate(
        IReadOnlyList<MeasuredBand> measured,
        BandBaselineDocument baseline,
        IReadOnlyList<RegressionWaiver> waivers,
        string rubricVersion,
        DateOnly asOf)
    {
        ArgumentNullException.ThrowIfNull(measured);
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(waivers);
        ArgumentNullException.ThrowIfNull(rubricVersion);

        var rows = new List<GateRow>();
        var diagnostics = new List<HarnessDiagnostic>();
        var updates = new List<BandBaselineEntry>();

        foreach (MeasuredBand file in measured
            .OrderBy(file => file.FileId, StringComparer.Ordinal)
            .ThenBy(file => file.Profile, StringComparer.Ordinal))
        {
            BandBaselineEntry? recorded = BandBaseline.Find(baseline, file.FileId, file.Profile);
            bool comparable = recorded is not null
                && string.Equals(recorded.RubricVersion, rubricVersion, StringComparison.Ordinal);

            BandMovement movement = recorded is null
                ? BandMovement.Introduced
                : !comparable
                    ? BandMovement.RubricChanged
                    : Compare(recorded, file);

            RegressionWaiver? waiver = movement == BandMovement.Regressed
                ? RegressionWaivers.Find(waivers, file.FileId, file.Profile)
                : null;

            bool waived = waiver is not null && waiver.IsLiveOn(asOf);

            rows.Add(new GateRow(
                file.FileId,
                file.Profile,
                file.Band,
                file.Criticals,
                comparable ? recorded!.Band : null,
                comparable ? recorded!.Criticals : null,
                recorded?.RubricVersion,
                movement,
                waived));

            switch (movement)
            {
                case BandMovement.Regressed when !waived:
                    diagnostics.Add(Hrn.BandRegression(
                        file.FileId,
                        file.Profile,
                        Describe(recorded!.Band, recorded.Criticals),
                        Describe(file.Band, file.Criticals)));

                    if (waiver is not null)
                    {
                        // Expired, and the regression it covered is live: say so beside the failure,
                        // because "this used to be waived" is the fact that decides what to do next.
                        diagnostics.Add(Hrn.WaiverExpired(
                            file.FileId,
                            file.Profile,
                            waiver.Expiry.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                    }

                    break;

                case BandMovement.Improved:
                case BandMovement.Introduced:
                case BandMovement.RubricChanged:
                    // Rule 4's ratchet, and the populate path with it: a file the baseline has never
                    // seen, or one whose recorded band was computed under another rubric, gets the
                    // band this run measured. That is how the first clean signed run fills an empty
                    // baseline, and how a rubric bump re-opens one, without either being a verdict.
                    //
                    // Public tier only, for the reason BandBaseline refuses a confidential row on
                    // the way in: that file is committed and published, and §1.6 keeps per-file rows
                    // for the confidential tier out of every published document. Defensive rather
                    // than load-bearing today — a nightly reads the public tier and no store, on
                    // every machine including the registered one (FS-13 `OPEN-34`), so no CNF- band
                    // reaches this switch — and it is here so that the day one can, this ratchet
                    // cannot be the thing that publishes it. `harness score` already produces such a
                    // band on the registered machine, which is what turned that day from
                    // hypothetical into pending.
                    if (!ConfidentialIsolation.IsConfidentialId(file.FileId))
                    {
                        updates.Add(new BandBaselineEntry(
                            file.FileId, file.Profile, rubricVersion, file.Band, file.Criticals));
                    }

                    break;

                case BandMovement.Unchanged:
                case BandMovement.Regressed:
                default:
                    break;
            }
        }

        // Every waiver that has lapsed, whether or not it is covering anything today. A row that has
        // quietly stopped protecting a file is dead config, and the point of an expiry date is that
        // somebody looks again — which they cannot do if the lapse is silent.
        foreach (RegressionWaiver waiver in waivers
            .Where(waiver => !waiver.IsLiveOn(asOf))
            .Where(waiver => !rows.Any(row =>
                row.Movement == BandMovement.Regressed
                && string.Equals(row.FileId, waiver.Id, StringComparison.Ordinal)
                && string.Equals(row.Profile, waiver.Profile, StringComparison.Ordinal)))
            .OrderBy(waiver => waiver.Id, StringComparer.Ordinal)
            .ThenBy(waiver => waiver.Profile, StringComparer.Ordinal))
        {
            diagnostics.Add(Hrn.WaiverExpired(
                waiver.Id,
                waiver.Profile,
                waiver.Expiry.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        }

        return new GateResult(rows, diagnostics, BandBaseline.With(baseline, updates), asOf)
        {
            BaselineMoved = updates.Count > 0,
        };
    }

    /// <summary>
    /// RUBRIC §6's regression test, as FS-13 §4.2 rule 3 states it, over one comparable pair.
    /// </summary>
    /// <remarks>
    /// Two disjuncts, because rule 3 writes two: "any file whose band letter worsens (A→B, B→C, C→D,
    /// or any new CRITICAL)". The letters order themselves — <c>A</c> &lt; <c>B</c> &lt; <c>C</c>
    /// &lt; <c>D</c> ordinally is best to worst — so a multi-letter jump needs no case of its own.
    /// The CRITICAL disjunct is only ever independent for a file already at band D, and FS-13
    /// <c>OPEN-31</c> carries the reading and what would settle it.
    /// </remarks>
    private static BandMovement Compare(BandBaselineEntry recorded, MeasuredBand measured)
    {
        // The CRITICAL comparison is written unconditionally rather than "only at an equal letter",
        // and today the two are the same test: `RubricVerdict.From` and this baseline's own reader
        // both make band D exactly the files with at least one CRITICAL, so a count can only differ
        // from the letter's implication at D. Left as the wider form because it is the one that
        // stays right if RUBRIC §6 ever bands on something other than the CRITICAL count — the
        // equivalence is a property of §6 today, not of this comparison.
        if (measured.Band > recorded.Band || measured.Criticals > recorded.Criticals)
        {
            return BandMovement.Regressed;
        }

        return measured.Band < recorded.Band || measured.Criticals < recorded.Criticals
            ? BandMovement.Improved
            : BandMovement.Unchanged;
    }

    /// <summary>A band and its CRITICAL count, as a diagnostic names the pair.</summary>
    /// <param name="band">RUBRIC §6's letter.</param>
    /// <param name="criticals">How many CRITICAL findings stood behind it.</param>
    /// <returns>The clause, e.g. <c>B (0 CRITICAL)</c>.</returns>
    internal static string Describe(char band, int criticals) =>
        band + " (" + criticals.ToString(CultureInfo.InvariantCulture) + " CRITICAL)";
}
