using System.Text;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <see cref="GuardedPackage"/> as a shipped <see cref="IDisposable"/>: who owns the container
/// stream, what a disposed package does, and what happens when the <see cref="OpcPart"/> handed
/// to <see cref="GuardedPackage.OpenPart(OpcPart)"/> is not one this package produced. All four
/// are public-surface contracts a consumer can reach without writing a hostile file.
/// </summary>
public sealed class PackageLifetimeTests
{
    [Fact]
    public void Disposing_twice_is_safe()
    {
        using ResourceGovernor governor = GuardedRun.Governor();
        var package = GuardedPackage.Open(
            new MemoryStream(HostileFileFactory.BuildBenign(), writable: false),
            governor);

        package.Dispose();
        Should.NotThrow(package.Dispose);
    }

    [Fact]
    public void A_disposed_package_refuses_to_be_used()
    {
        using ResourceGovernor governor = GuardedRun.Governor();
        var package = GuardedPackage.Open(
            new MemoryStream(HostileFileFactory.BuildBenign(), writable: false),
            governor);
        OpcPart part = package.Parts[0];

        package.Dispose();

        Should.Throw<ObjectDisposedException>(() => package.OpenPart(part));
        Should.Throw<ObjectDisposedException>(() => package.OpenPart(part, new ReportBuilder(GuardedRun.Messages)));
        Should.Throw<ObjectDisposedException>(
            () => package.CheckUnreadParts(new ReportBuilder(GuardedRun.Messages)));
        Should.Throw<ObjectDisposedException>(() => package.TryGetPart("xl/workbook.xml", out _));
    }

    [Fact]
    public void A_package_over_a_caller_supplied_stream_does_not_close_it()
    {
        // The Stream overload documents that the caller keeps ownership. A package that closed
        // it anyway would break a host that walks the same upload twice.
        using var stream = new MemoryStream(HostileFileFactory.BuildBenign(), writable: false);
        using ResourceGovernor governor = GuardedRun.Governor();

        GuardedPackage.Open(stream, governor).Dispose();

        stream.CanRead.ShouldBeTrue();
        using var again = GuardedPackage.Open(stream, governor);
        again.Parts.Count.ShouldBe(5);
    }

    [Fact]
    public void A_package_over_a_path_closes_the_file_it_opened()
    {
        // The path overload owns its FileStream. On Windows a still-open handle makes the delete
        // below fail, so this asserts the handle is gone rather than that Dispose was called.
        string path = Path.Combine(Path.GetTempPath(), $"rendlio-lifetime-{Guid.NewGuid():N}.xlsx");
        File.WriteAllBytes(path, HostileFileFactory.BuildBenign());
        try
        {
            using (ResourceGovernor governor = GuardedRun.Governor())
            {
                GuardedPackage.Open(path, governor).Dispose();
            }

            Should.NotThrow(() => File.Delete(path));
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public void A_part_from_another_package_is_refused()
    {
        byte[] container = HostileFileFactory.BuildBenign();
        using ResourceGovernor governor = GuardedRun.Governor();
        using var first = GuardedPackage.Open(new MemoryStream(container, writable: false), governor);
        using var second = GuardedPackage.Open(new MemoryStream(container, writable: false), governor);

        // Same name, same sizes, different package — identity is the instance, not the value,
        // because the record the part came from is what carries the validated ZIP offsets.
        Should.Throw<ArgumentException>(() => second.OpenPart(first.Parts[0]));
        Should.Throw<ArgumentException>(
            () => second.OpenPart(first.Parts[0], new ReportBuilder(GuardedRun.Messages)));
    }

    [Fact]
    public void The_calls_that_report_damage_need_a_part_and_a_report()
    {
        // A caller that forgot the report would otherwise be handed damaged content without a word.
        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(
            new MemoryStream(HostileFileFactory.BuildBenign(), writable: false),
            governor);

        Should.Throw<ArgumentNullException>(() => package.OpenPart(package.Parts[0], null!));
        Should.Throw<ArgumentNullException>(() => package.OpenPart(null!, new ReportBuilder(GuardedRun.Messages)));
        Should.Throw<ArgumentNullException>(() => package.CheckUnreadParts(null!));
    }

    [Fact]
    public void A_hand_built_part_with_forged_sizes_cannot_be_opened()
    {
        // OpcPart is a public record, so a consumer can construct one naming a real part and
        // declaring whatever sizes it likes. Those sizes seed the output buffer and are checked
        // against the per-entry cap, so the package must read them from its own record instead.
        using ResourceGovernor governor = GuardedRun.Governor();
        using var package = GuardedPackage.Open(
            new MemoryStream(HostileFileFactory.BuildBenign(), writable: false),
            governor);

        var forged = new OpcPart("xl/workbook.xml", CompressedSize: 4, UncompressedSize: long.MaxValue);

        Should.Throw<ArgumentException>(() => package.OpenPart(forged));
    }

    [Fact]
    public void An_already_cancelled_host_token_stops_the_walk_before_it_starts()
    {
        // FS-12 §9: the walk's first act is a checkpoint, so a host that cancelled before
        // calling gets no parts and no work — and OperationCanceledException, not W8109.
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, cancelled.Token);

        Should.Throw<OperationCanceledException>(() => GuardedPackage.Open(
            new MemoryStream(HostileFileFactory.BuildBenign(), writable: false),
            governor));
    }

    [Fact]
    public void Cancelling_between_parts_stops_the_walk_partway()
    {
        using var cancellation = new CancellationTokenSource();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, cancellation.Token);
        using var package = GuardedPackage.Open(
            new MemoryStream(HostileFileFactory.BuildBenign(), writable: false),
            governor);

        using MemoryStream first = package.OpenPart(package.Parts[0]);
        Encoding.UTF8.GetString(first.ToArray()).ShouldNotBeEmpty();

        cancellation.Cancel();

        Should.Throw<OperationCanceledException>(() => package.OpenPart(package.Parts[1]));
    }

    [Fact]
    public void Cancelling_stops_the_check_of_the_parts_nobody_reads()
    {
        // That check reads bytes no conversion asked for, up to the run's whole size limit, so it
        // has to be as easy to stop as the reading of a part that is printed.
        using var cancellation = new CancellationTokenSource();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, cancellation.Token);
        using var package = GuardedPackage.Open(
            new MemoryStream(HostileFileFactory.BuildBenign(), writable: false),
            governor);
        var report = new ReportBuilder(GuardedRun.Messages);

        cancellation.Cancel();

        Should.Throw<OperationCanceledException>(() => package.CheckUnreadParts(report));
    }

    [Fact]
    public void The_deadline_stops_the_check_of_the_parts_nobody_reads()
    {
        var time = new FakeTimeProvider();
        using var governor = new ResourceGovernor(
            ResourceLimits.Defaults with { Timeout = TimeSpan.FromSeconds(60) },
            time,
            CancellationToken.None);
        using var package = GuardedPackage.Open(
            new MemoryStream(HostileFileFactory.BuildBenign(), writable: false),
            governor);

        time.Advance(TimeSpan.FromSeconds(61));

        Should.Throw<ResourceLimitException>(
                () => package.CheckUnreadParts(new ReportBuilder(GuardedRun.Messages)))
            .Kind.ShouldBe(LimitKind.Timeout);
    }
}
