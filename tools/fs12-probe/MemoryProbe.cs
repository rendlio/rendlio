using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Rendlio.Tools.Fs12Probe;

/// <summary>
/// The OPEN-1 measurement (FS-12 §7): which sampling rule tracks the memory pressure an
/// operator actually provisions for. Runs the two workloads the open decision names — a 90 MP
/// image decode buffer and a 10M-cell retained model — and records every candidate rule at each
/// step, alongside the number the OS or the container charges us for.
/// </summary>
/// <remarks>
/// The 90 MP buffer is allocated twice: once natively (what a SkiaSharp decode does, per FS-12
/// §7.4) and once on the managed heap. The two cases are the whole substance of the decision —
/// a GC-heap-based rule can see the second and is blind to the first.
/// </remarks>
internal static class MemoryProbe
{
    /// <summary>The decode cap from the FS-12 §5 registry, which is what "90 MP" means here.</summary>
    private const long ImagePixels = 90_000_000L;

    /// <summary>FS-12 §7.4's registration size for one decode: width × height × 4.</summary>
    private const long ImageBytes = ImagePixels * 4;

    /// <summary>The parse workload the open decision names.</summary>
    private const int CellCount = 10_000_000;

    /// <summary>Bytes the governor would have registered through <c>AddTrackedNativeBytes</c>.</summary>
    private static long _trackedNativeBytes;

    // Held in static fields rather than locals: a static field is unambiguously a GC root, so
    // the samples below do not depend on how the JIT reasons about a local's liveness.
    private static byte[] _pixels = [];
    private static ProbeCell[] _cells = [];

    internal static void Run()
    {
        var samples = new List<MemorySample>();

        WriteEnvironment();

        Collect();
        samples.Add(MemorySample.Take("0 baseline (after forced Gen2)"));

        MeasureNativeDecodeBuffer(samples);
        MeasureManagedDecodeBuffer(samples);
        MeasureRetainedCellModel(samples);

        WriteOsTable(samples);
        WriteGcTable(samples);
        WriteRuleTable(samples);
    }

    /// <summary>
    /// The FS-12 §7.4 case: a decode buffer allocated outside the managed heap, registered with
    /// the governor exactly as the shipped code registers it.
    /// </summary>
    private static void MeasureNativeDecodeBuffer(List<MemorySample> samples)
    {
        nint buffer = Marshal.AllocHGlobal((nint)ImageBytes);
        try
        {
            Track(ImageBytes);
            TouchEveryPage(buffer, ImageBytes);

            // No collection here on purpose: this is the state a checkpoint finds itself in.
            samples.Add(MemorySample.Take("1 native 90 MP buffer resident"));

            Collect();
            samples.Add(MemorySample.Take("2 native 90 MP + forced Gen2 (§7 item 2)"));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
            Track(-ImageBytes);
        }

        Collect();
        samples.Add(MemorySample.Take("3 native 90 MP released"));
    }

    /// <summary>The same buffer on the managed heap, where a GC-heap rule can see it.</summary>
    private static void MeasureManagedDecodeBuffer(List<MemorySample> samples)
    {
        _pixels = GC.AllocateUninitializedArray<byte>((int)ImageBytes, pinned: false);
        for (int offset = 0; offset < _pixels.Length; offset += Environment.SystemPageSize)
        {
            _pixels[offset] = 1;
        }

        samples.Add(MemorySample.Take("4 managed 90 MP buffer resident"));

        Collect();
        samples.Add(MemorySample.Take("5 managed 90 MP + forced Gen2"));

        _pixels = [];

        Collect();
        samples.Add(MemorySample.Take("6 managed 90 MP released"));
    }

    /// <summary>
    /// The parse case: ten million small live objects, which is what a 10M-cell model is. This
    /// is the workload where the managed heap and the working set drift apart in the other
    /// direction — the heap shrinks on release, the working set does not follow immediately.
    /// </summary>
    private static void MeasureRetainedCellModel(List<MemorySample> samples)
    {
        _cells = new ProbeCell[CellCount];
        for (int index = 0; index < _cells.Length; index++)
        {
            _cells[index] = new ProbeCell
            {
                Row = index / 16_384,
                Column = index % 16_384,
                Number = index,
            };
        }

        samples.Add(MemorySample.Take("7 10M cells retained"));

        Collect();
        samples.Add(MemorySample.Take("8 10M cells + forced Gen2"));

        _cells = [];

        Collect();
        samples.Add(MemorySample.Take("9 10M cells released"));
    }

    /// <summary>One model cell, sized like a parsed cell record rather than like a byte.</summary>
    private sealed class ProbeCell
    {
        internal int Row { get; init; }

        internal int Column { get; init; }

        internal double Number { get; init; }

        internal string? Text { get; init; }
    }

    /// <summary>
    /// Faults in every page of a native buffer, so the OS counts it as resident. A fresh
    /// <c>malloc</c> of this size is mapped lazily; without this the buffer would be invisible
    /// to every counter in the report and the measurement would say nothing.
    /// </summary>
    private static void TouchEveryPage(nint buffer, long bytes)
    {
        int page = Environment.SystemPageSize;
        for (long offset = 0; offset < bytes; offset += page)
        {
            Marshal.WriteByte(buffer, (int)offset, 1);
        }
    }

    /// <summary>Mirrors <c>ResourceGovernor.AddTrackedNativeBytes</c>, including its GC pressure.</summary>
    private static void Track(long bytes)
    {
        _trackedNativeBytes += bytes;
        if (bytes > 0)
        {
            GC.AddMemoryPressure(bytes);
        }
        else if (bytes < 0)
        {
            GC.RemoveMemoryPressure(-bytes);
        }
    }

    /// <summary>The collection FS-12 §7 item 2 forces before it re-samples.</summary>
    private static void Collect() =>
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);

    private static void WriteEnvironment()
    {
        GCMemoryInfo info = GC.GetGCMemoryInfo();

        Console.WriteLine("## Host");
        Console.WriteLine();
        Console.WriteLine("| property | value |");
        Console.WriteLine("|---|---|");
        Console.WriteLine($"| RID | {RuntimeInformation.RuntimeIdentifier} |");
        Console.WriteLine($"| runtime | {RuntimeInformation.FrameworkDescription} |");
        Console.WriteLine($"| OS | {RuntimeInformation.OSDescription} |");
        Console.WriteLine($"| processors | {Format(Environment.ProcessorCount)} |");
        Console.WriteLine($"| page size | {Format(Environment.SystemPageSize)} B |");
        Console.WriteLine($"| GC server mode | {System.Runtime.GCSettings.IsServerGC} |");
        Console.WriteLine($"| GC latency mode | {System.Runtime.GCSettings.LatencyMode} |");
        Console.WriteLine($"| GCMemoryInfo.TotalAvailableMemoryBytes | {Mib(info.TotalAvailableMemoryBytes)} |");
        Console.WriteLine($"| GCMemoryInfo.HighMemoryLoadThresholdBytes | {Mib(info.HighMemoryLoadThresholdBytes)} |");
        Console.WriteLine($"| cgroup v2 memory.max | {CgroupValue("memory.max")} |");
        Console.WriteLine($"| cgroup v2 memory.high | {CgroupValue("memory.high")} |");
        Console.WriteLine($"| 90 MP decode buffer | {Mib(ImageBytes)} |");
        Console.WriteLine($"| model cells | {Format(CellCount)} |");
        Console.WriteLine();
    }

    private static void WriteOsTable(List<MemorySample> samples)
    {
        Console.WriteLine("## What the OS or the container charges us for");
        Console.WriteLine();
        Console.WriteLine(
            "| scenario | Environment.WorkingSet | Process.WorkingSet64 | Process.PrivateMemorySize64 "
                + "| /proc/self/statm RSS | cgroup memory.current | cgroup memory.peak |");
        Console.WriteLine("|---|---:|---:|---:|---:|---:|---:|");
        foreach (MemorySample sample in samples)
        {
            Console.WriteLine(
                $"| {sample.Label} | {Mib(sample.EnvironmentWorkingSet)} | {Mib(sample.ProcessWorkingSet)} "
                    + $"| {Mib(sample.ProcessPrivateBytes)} | {Mib(sample.ProcRss)} "
                    + $"| {Mib(sample.CgroupCurrent)} | {Mib(sample.CgroupPeak)} |");
        }

        Console.WriteLine();
    }

    private static void WriteGcTable(List<MemorySample> samples)
    {
        Console.WriteLine("## What the GC reports");
        Console.WriteLine();
        Console.WriteLine(
            "| scenario | GC.GetTotalMemory(false) | HeapSizeBytes | FragmentedBytes | TotalCommittedBytes "
                + "| MemoryLoadBytes | GC index | tracked native |");
        Console.WriteLine("|---|---:|---:|---:|---:|---:|---:|---:|");
        foreach (MemorySample sample in samples)
        {
            Console.WriteLine(
                $"| {sample.Label} | {Mib(sample.ManagedTotal)} | {Mib(sample.HeapSizeBytes)} "
                    + $"| {Mib(sample.FragmentedBytes)} | {Mib(sample.TotalCommittedBytes)} "
                    + $"| {Mib(sample.MemoryLoadBytes)} | {Format(sample.GcIndex)} "
                    + $"| {Mib(sample.TrackedNativeBytes)} |");
        }

        Console.WriteLine();
    }

    /// <summary>
    /// The comparison the decision turns on: each candidate rule against the number that would
    /// actually get the process killed. On Windows that number is the working set, so rule A is
    /// exact there by construction and the column to read is how far the others drift. Inside a
    /// memory-capped container the truth is <c>memory.current</c>, and rule A is measured too.
    /// </summary>
    private static void WriteRuleTable(List<MemorySample> samples)
    {
        Console.WriteLine("## Candidate rules vs the charged number");
        Console.WriteLine();
        Console.WriteLine(
            "| scenario | charged | A working set | B heap+tracked | C managed+tracked | D committed+tracked |");
        Console.WriteLine("|---|---:|---:|---:|---:|---:|");
        foreach (MemorySample sample in samples)
        {
            long charged = sample.ChargedBytes;
            Console.WriteLine(
                $"| {sample.Label} | {Mib(charged)} | {WithError(sample.RuleWorkingSet, charged)} "
                    + $"| {WithError(sample.RuleHeapPlusTracked, charged)} "
                    + $"| {WithError(sample.RuleManagedPlusTracked, charged)} "
                    + $"| {WithError(sample.RuleCommittedPlusTracked, charged)} |");
        }

        Console.WriteLine();
        Console.WriteLine(
            "`charged` = cgroup v2 `memory.current` when this process runs under a cgroup memory "
                + "limit, else the process working set.");
    }

    /// <summary>A rule's value with its signed error against the charged number.</summary>
    private static string WithError(long value, long charged)
    {
        if (charged <= 0)
        {
            return Mib(value);
        }

        double error = 100.0 * (value - charged) / charged;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Mib(value)} ({error:+0;-0;0}%)");
    }

    /// <summary>Formats bytes as MiB, or a dash when the counter is not available on this host.</summary>
    private static string Mib(long? bytes) =>
        bytes is long value
            ? string.Create(CultureInfo.InvariantCulture, $"{value / (1024.0 * 1024.0):0.0}")
            : "—";

    private static string Format(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>Reads one cgroup v2 interface file, or null when this host has no cgroup v2.</summary>
    private static string CgroupValue(string file)
    {
        string path = "/sys/fs/cgroup/" + file;
        if (!OperatingSystem.IsLinux() || !File.Exists(path))
        {
            return "—";
        }

        return File.ReadAllText(path, Encoding.UTF8).Trim();
    }

    /// <summary>Every counter, read at one instant.</summary>
    private sealed record MemorySample(
        string Label,
        long EnvironmentWorkingSet,
        long ProcessWorkingSet,
        long ProcessPrivateBytes,
        long? ProcRss,
        long? CgroupCurrent,
        long? CgroupPeak,
        long ManagedTotal,
        long HeapSizeBytes,
        long FragmentedBytes,
        long TotalCommittedBytes,
        long MemoryLoadBytes,
        long GcIndex,
        long TrackedNativeBytes)
    {
        /// <summary>The number that decides whether this process survives.</summary>
        internal long ChargedBytes => CgroupCurrent ?? ProcessWorkingSet;

        internal long RuleWorkingSet => EnvironmentWorkingSet;

        internal long RuleHeapPlusTracked => HeapSizeBytes + TrackedNativeBytes;

        internal long RuleManagedPlusTracked => ManagedTotal + TrackedNativeBytes;

        internal long RuleCommittedPlusTracked => TotalCommittedBytes + TrackedNativeBytes;

        internal static MemorySample Take(string label)
        {
            GCMemoryInfo info = GC.GetGCMemoryInfo();

            // System.Diagnostics.Process is RENDLIO001-banned in src/ and deliberately used
            // here: cross-checking Environment.WorkingSet against the counter FS-12 OPEN-1
            // names ("Environment.WorkingSet64", i.e. Process.WorkingSet64) is the only way to
            // establish that the engine's accessible member reads the same number.
            using var process = System.Diagnostics.Process.GetCurrentProcess();

            return new MemorySample(
                label,
                Environment.WorkingSet,
                process.WorkingSet64,
                process.PrivateMemorySize64,
                ReadProcRss(),
                ReadCgroupBytes("memory.current"),
                ReadCgroupBytes("memory.peak"),
                GC.GetTotalMemory(forceFullCollection: false),
                info.HeapSizeBytes,
                info.FragmentedBytes,
                info.TotalCommittedBytes,
                info.MemoryLoadBytes,
                info.Index,
                _trackedNativeBytes);
        }

        /// <summary>Resident set from <c>/proc/self/statm</c> field 2, in bytes.</summary>
        private static long? ReadProcRss()
        {
            if (!OperatingSystem.IsLinux() || !File.Exists("/proc/self/statm"))
            {
                return null;
            }

            string[] fields = File.ReadAllText("/proc/self/statm", Encoding.UTF8)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);

            return fields.Length >= 2 && long.TryParse(fields[1], CultureInfo.InvariantCulture, out long pages)
                ? pages * Environment.SystemPageSize
                : null;
        }

        private static long? ReadCgroupBytes(string file)
        {
            string path = "/sys/fs/cgroup/" + file;
            if (!OperatingSystem.IsLinux() || !File.Exists(path))
            {
                return null;
            }

            string text = File.ReadAllText(path, Encoding.UTF8).Trim();
            return long.TryParse(text, CultureInfo.InvariantCulture, out long bytes) ? bytes : null;
        }
    }
}
