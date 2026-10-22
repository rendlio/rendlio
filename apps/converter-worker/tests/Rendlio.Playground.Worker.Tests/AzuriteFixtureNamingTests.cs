using System.Text.RegularExpressions;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// <see cref="AzuriteFixture.QueueName"/>'s contract: the row reaches the name, and the name is one
/// Azure Queue Storage will accept.
/// </summary>
/// <remarks>
/// <para><b>These rows need no emulator and no daemon</b>, for the same reason
/// <see cref="AzuriteFixtureReportTests"/>' do and with the same consequence: no
/// <c>[Trait(<see cref="AzuriteRows.Name"/>, …)]</c>, no collection, so <c>tools/linux-gate</c> runs
/// them on the leg that cannot start a container. Nothing here asks the service anything — the method
/// composes a string and registers it, and both halves are checkable in memory.</para>
/// <para><b>What went unpinned, and why it is worth a row.</b> The <c>row</c> argument used to be
/// validated and then discarded: the parameter was checked for null, the name was built from
/// <c>conv-</c> and a GUID alone, and every call site's <c>nameof(…)</c> went nowhere. The doc and the
/// inline comment both promised a name whose leftovers would say which row left them behind, so the
/// defect was invisible from anything but the body. It is fixed — and nothing guarded the fix, which
/// means discarding the argument a second time would have left this whole assembly green. That is what
/// the first two rows below are: a prefix that can only be there if the argument was used.</para>
/// <para><b>And the sanitising is the other half.</b> A queue name is 3-63 characters of lower-case
/// alphanumerics and dashes and may not start or end with one, so a row name — which is a C#
/// identifier, mixed case with underscores, routinely past 60 characters on its own — cannot be
/// concatenated in raw. The truncation, the case-folding, the underscore-to-dash substitution and the
/// trailing-dash trim are four decisions with one observable consequence each, and they are asserted
/// as the literal name they produce rather than by re-running the same transformation over the input:
/// a guard that recomputed <c>Slug</c> would agree with whatever <c>Slug</c> became.</para>
/// </remarks>
public sealed class AzuriteFixtureNamingTests
{
    /// <summary>What Azure Queue Storage accepts, minus the length rule asserted separately.</summary>
    private static readonly Regex Legal = new("^[a-z0-9][a-z0-9-]*[a-z0-9]$", RegexOptions.None, TimeSpan.FromSeconds(5));

    [Fact]
    public void Given_a_row_name_When_a_queue_is_named_for_it_Then_the_row_is_in_the_name()
    {
        // THE regression row. Before the fix the argument was validated and thrown away, so this
        // prefix was `conv-` followed by the GUID — and every nameof() at every call site was
        // decoration. A leftover queue is only attributable to the row that left it if the row is in
        // the name.
        //
        // The literal is spelled out rather than derived: 20 characters of the input (SlugLength),
        // lower-cased, with each underscore become a dash. Deriving it from the input here would be
        // re-implementing Slug, and a guard that re-implements the thing it guards agrees with it
        // however it changes.
        AzuriteFixture fixture = new();

        fixture.QueueName("Given_a_Row_Name_That_Is_Longer_Than_The_Slug")
            .ShouldStartWith("conv-given-a-row-name-tha-");
    }

    [Fact]
    public void Given_a_row_name_that_truncates_onto_a_dash_When_it_is_named_Then_the_dash_is_trimmed()
    {
        // The trailing-dash trim, which is not a nicety: a queue name may not END in a dash, and a
        // 20-character truncation lands on one often enough to matter — every one of this suite's own
        // call sites passes a Given_When_Then identifier, so a dash is at every word boundary.
        //
        // 'Given_a_Row_Name_Xy_' is exactly SlugLength characters and its last one is the underscore,
        // so the untrimmed slug would end 'xy-' and the name would carry 'xy--<guid>' — two dashes in
        // a row, which Azure rejects on its own account.
        AzuriteFixture fixture = new();
        string name = fixture.QueueName("Given_a_Row_Name_Xy_");

        name.ShouldStartWith("conv-given-a-row-name-xy-");
        name.ShouldNotContain("--");
    }

    [Fact]
    public void Given_any_row_name_this_suite_uses_When_it_is_named_Then_the_name_is_one_Azure_accepts()
    {
        // The names this fixture is actually asked for are C# identifiers, and the longest of them are
        // the round-trip rows' own — which is the case the 63-character ceiling exists against. Taken
        // from nameof() rather than from a literal so that renaming one of those rows re-checks it.
        string[] rows =
        [
            nameof(AzureStorageRoundTripTests
                .Given_a_section_4_message_on_a_real_queue_When_the_deployed_host_runs_Then_the_job_is_converted_and_retired),
            nameof(AzureStorageRoundTripTests
                .Given_a_queue_that_was_never_created_When_the_consumer_receives_Then_it_faults_rather_than_reporting_it_empty),
            "x",
        ];

        AzuriteFixture fixture = new();

        foreach (string row in rows)
        {
            string name = fixture.QueueName(row);

            // conv- + 20 + - + a 32-character GUID is 58, and the ceiling is 63. The lower bound is
            // Azure's too and no name here can approach it, but a future Slug that returned nothing
            // for an input it did not like would.
            name.Length.ShouldBeInRange(3, 63, name);
            Legal.IsMatch(name).ShouldBeTrue(name);
        }
    }

    [Fact]
    public void Given_the_same_row_twice_When_it_is_named_twice_Then_the_two_runs_cannot_collide()
    {
        // The isolation half. The prefix is deliberately NOT unique — it is the row, and the row asks
        // more than once — so the GUID is the whole of what keeps two calls, two runs and a
        // developer's own local job apart in an ambient emulator nothing wipes between runs.
        AzuriteFixture fixture = new();
        const string Row = nameof(Given_the_same_row_twice_When_it_is_named_twice_Then_the_two_runs_cannot_collide);

        fixture.QueueName(Row).ShouldNotBe(fixture.QueueName(Row));
    }

    [Fact]
    public void Given_no_row_name_at_all_When_a_queue_is_named_Then_it_is_refused_rather_than_named_anyway()
    {
        // The argument contract, which is what makes the prefix above trustworthy: a null or blank row
        // cannot quietly produce a `conv--<guid>` that names nobody. Null is the derived type, because
        // ThrowIfNullOrWhiteSpace separates the two and a caller that catches one should not be given
        // the other.
        AzuriteFixture fixture = new();

        Should.Throw<ArgumentNullException>(() => fixture.QueueName(null!));
        Should.Throw<ArgumentException>(() => fixture.QueueName(string.Empty));
        Should.Throw<ArgumentException>(() => fixture.QueueName("   "));
    }
}
