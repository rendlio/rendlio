using System.Reflection;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §6.2's contract, as a shape rather than as prose: one seam with two implementers, §6.2's
/// three members inherited unchanged, one member added, and an <c>AdapterResult</c> that carries no
/// clock.
/// </summary>
/// <remarks>
/// <para><strong>Why any of this needs reflection when the compiler sees most of it.</strong> A
/// member added to <see cref="ICompetitorAdapter"/> breaks every implementer, and a member
/// re-declared from the base is a <c>CS0108</c> — which this repository builds as an error — so both
/// are caught at build time <em>as long as the change stops there</em>. What the compiler cannot see
/// is a member added together with the one line that satisfies it, or a field appended to
/// <see cref="AdapterResult"/> with a default value so that no construction site has to change.
/// Those are the edits FS-13 §6's amendment of 2026-11-22 rules out in words, and this suite is
/// where the words are checkable.</para>
/// <para>Held here rather than beside the pipeline's own contract suite because the sentences being
/// pinned are §6's, and §6 is this front's: <c>tests/Rendlio.Harness</c> holds what
/// <see cref="ICandidateAdapter"/> owes step 1.</para>
/// </remarks>
public sealed class CompetitorSeamTests
{
    [Fact]
    public void The_competitor_seam_derives_from_the_step_one_seam_rather_than_standing_beside_it()
    {
        // FS-13 §6 rule 1: "only step 1 changes". A parallel interface declaring §6.2's three
        // members again would have made that a claim in prose — the pipeline would consume one of
        // the two and a competitor would implement the other.
        typeof(ICompetitorAdapter).GetInterfaces().ShouldBe([typeof(ICandidateAdapter)]);
        typeof(ICandidateAdapter).IsAssignableFrom(typeof(ICompetitorAdapter)).ShouldBeTrue();
    }

    [Fact]
    public void The_competitor_seam_adds_exactly_one_member_and_it_is_the_reported_version()
    {
        // §6.2's three members can supply only the pinned half of rule 3's comparison, which is the
        // whole reason for the addition — and the reason it is one. A second member here is a
        // widening of the published seam and belongs in an FS-13 §6.2 amendment, not in a commit.
        MethodInfo declared = typeof(ICompetitorAdapter)
            .GetMembers(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .ShouldHaveSingleItem()
            .ShouldBeAssignableTo<MethodInfo>();

        declared.Name.ShouldBe(nameof(ICompetitorAdapter.ReportedVersionAsync));
        declared.ReturnType.ShouldBe(typeof(Task<string>));
        declared.GetParameters().Select(parameter => parameter.ParameterType)
            .ShouldBe([typeof(CancellationToken)]);
    }

    [Fact]
    public void The_three_members_fs13_6_2_writes_are_the_base_seams_and_are_unchanged()
    {
        // §6.2, verbatim: `string Name { get; } string Version { get; }
        // Task<AdapterResult> ConvertAsync(string xlsxPath, string pdfOutPath, CancellationToken ct);`
        // Get-only, because a settable Version on a competitor adapter would let a pin be edited
        // after the drift check made its comparison.
        foreach (string name in new[] { nameof(ICandidateAdapter.Name), nameof(ICandidateAdapter.Version) })
        {
            PropertyInfo property = typeof(ICandidateAdapter).GetProperty(name).ShouldNotBeNull();

            property.PropertyType.ShouldBe(typeof(string));
            property.CanRead.ShouldBeTrue();
            property.CanWrite.ShouldBeFalse(name + " is read by the harness, never set by it");
        }

        MethodInfo convert = typeof(ICandidateAdapter)
            .GetMethod(nameof(ICandidateAdapter.ConvertAsync))
            .ShouldNotBeNull();

        convert.ReturnType.ShouldBe(typeof(Task<AdapterResult>));
        convert.GetParameters().Select(parameter => parameter.ParameterType)
            .ShouldBe([typeof(string), typeof(string), typeof(CancellationToken)]);
    }

    [Fact]
    public void An_adapter_result_carries_no_clock()
    {
        // FS-13 §6's amendment: "`AdapterResult` is reused verbatim and gains nothing for
        // competitors — in particular no elapsed time: the harness contains no clock, a duration is
        // not a fidelity measurement, and §3.1's document has no field for one." A wall-clock number
        // in a record two runs over one corpus must write identically is the one thing that would
        // make them differ, and a defaulted property is how one would arrive without breaking a
        // single construction site.
        Type[] clocks = [typeof(TimeSpan), typeof(TimeSpan?), typeof(DateTime), typeof(DateTimeOffset)];
        string[] words = ["time", "elapsed", "duration", "millis", "seconds", "ticks", "stopwatch"];

        foreach (PropertyInfo property in Members(typeof(AdapterResult)))
        {
            clocks.ShouldNotContain(
                property.PropertyType,
                "AdapterResult." + property.Name + " is a clock reading");

            foreach (string word in words)
            {
                property.Name.Contains(word, StringComparison.OrdinalIgnoreCase).ShouldBeFalse(
                    "AdapterResult." + property.Name + " reads like a duration");
            }
        }
    }

    [Fact]
    public void An_adapter_result_is_fs13_step_ones_five_plus_the_three_the_pipeline_reads()
    {
        // The exact-set half, which is what a defaulted addition would trip over. The five
        // positional members are FS-13 §3 step 1's "engine version, options, CLI exit code" plus the
        // name and the engine's own diagnostics; `DocumentExpected` is FS-10 §4's scripting contract
        // read off the exit code, `Report` is what step 1 captured of the compat report and RUBRIC
        // §8's whole subject, and `FontSubstitutions` is step 5e's measurement input, derived from
        // it. Growing this set is an FS-13 §3.1 question, so it reddens here first.
        Members(typeof(AdapterResult)).Select(property => property.Name).Order(StringComparer.Ordinal)
            .ShouldBe(
                [
                    nameof(AdapterResult.CanonicalOptionsJson),
                    nameof(AdapterResult.Diagnostics),
                    nameof(AdapterResult.DocumentExpected),
                    nameof(AdapterResult.EngineName),
                    nameof(AdapterResult.EngineVersion),
                    nameof(AdapterResult.ExitCode),
                    nameof(AdapterResult.FontSubstitutions),
                    nameof(AdapterResult.Report),
                ],
                ignoreOrder: false);
    }

    /// <summary>
    /// One record's own instance properties, without the equality members the compiler writes.
    /// </summary>
    /// <remarks>
    /// <c>EqualityContract</c> is emitted for every record and is not a field of the contract; it is
    /// excluded by name rather than by an accessibility filter, because a record's accessibility for
    /// it depends on whether the type is sealed.
    /// </remarks>
    private static IEnumerable<PropertyInfo> Members(Type type) => type
        .GetProperties(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
        .Where(property => !string.Equals(property.Name, "EqualityContract", StringComparison.Ordinal));
}
