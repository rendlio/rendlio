using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-12 §3: the guarded walk, threat by threat. Each test builds the archive an attacker
/// would and asserts the code, the exit code, and — where it is the point — that nothing was
/// produced.
/// </summary>
[Collection(SerialWorkingDirectory.Name)]
public sealed class GuardedPackageTests
{
    private static GuardedPackage Open(byte[] container, ResourceGovernor governor) =>
        GuardedPackage.Open(new MemoryStream(container, writable: false), governor);

    [Fact]
    public void A_well_formed_package_lists_its_parts_in_central_directory_order()
    {
        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(HostileFileFactory.BuildBenign(), governor);

        package.Parts.Select(static p => p.Name).ShouldBe(
        [
            "[Content_Types].xml",
            "_rels/.rels",
            "xl/workbook.xml",
            "xl/_rels/workbook.xml.rels",
            "xl/worksheets/sheet1.xml",
        ]);
    }

    [Fact]
    public void A_part_reads_back_the_bytes_it_was_built_from()
    {
        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(HostileFileFactory.BuildBenign(), governor);

        package.TryGetPart("XL/WORKBOOK.XML", out OpcPart? part).ShouldBeTrue();
        using MemoryStream bytes = package.OpenPart(part!);

        Encoding.UTF8.GetString(bytes.ToArray()).ShouldContain("<sheet name=\"Sheet1\"");
    }

    [Fact]
    public void A_stored_part_reads_back_too()
    {
        byte[] container = ZipBuilder.Build(ZipEntrySpec.Text("a.xml", "<a/>", ZipMethod.Stored));
        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);

        using MemoryStream bytes = package.OpenPart(package.Parts[0]);
        Encoding.UTF8.GetString(bytes.ToArray()).ShouldBe("<a/>");
    }

    [Fact]
    public void Directory_entries_are_not_parts()
    {
        // Many producers write them; FS-12 §3.2's empty-segment rule is spelled "(//)" and is
        // not aimed at a trailing slash, so these are dropped rather than treated as hostile.
        byte[] container = ZipBuilder.Build(
            new ZipEntrySpec("xl/", []),
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>"));

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);

        package.Parts.Select(static p => p.Name).ShouldBe(["xl/workbook.xml"]);
    }

    [Fact]
    public void A_traversal_entry_name_is_W8005_and_exit_three()
    {
        byte[] container = ZipBuilder.Build(ZipEntrySpec.Text("../../evil.xml", "<evil/>"));

        InvalidContainerException exception = Should.Throw<InvalidContainerException>(() =>
        {
            using ResourceGovernor governor = GuardedRun.Governor();
            Open(container, governor).Dispose();
        });

        exception.Fault.Code.ShouldBe(SecurityWarnings.InvalidPartName);
        exception.Fault.ExitCode.ShouldBe(3);
        exception.Message.ShouldContain("../../evil.xml");
    }

    [Fact]
    public void A_duplicate_part_name_differing_only_in_case_is_W8006_and_exit_three()
    {
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<one/>"),
            ZipEntrySpec.Text("xl/Workbook.XML", "<two/>"));

        InvalidContainerException exception = Should.Throw<InvalidContainerException>(() =>
        {
            using ResourceGovernor governor = GuardedRun.Governor();
            Open(container, governor).Dispose();
        });

        exception.Fault.Code.ShouldBe(SecurityWarnings.DuplicatePartName);
        exception.Fault.ExitCode.ShouldBe(3);
    }

    /// <summary>
    /// FS-12 §3.1 step 3 refuses "encrypted entries" without qualifying which cipher.
    /// APPNOTE.TXT §4.4.4 spells three ways the general-purpose word says so: bit 0 (the
    /// traditional PKWARE cipher), bit 6 (strong encryption) and bit 13 (the local header
    /// masked, which central-directory encryption forces). Rendlio never decrypts — FS-12's
    /// scope table marks that permanently OUT — so all three are the same refusal, and each is
    /// asserted separately because a walk that lost the bit-6 or bit-13 arm would still pass
    /// on bit 0 alone.
    /// </summary>
    [Theory]
    [InlineData(0x0001)] // bit 0 — encrypted
    [InlineData(0x0040)] // bit 6 — strong encryption
    [InlineData(0x2000)] // bit 13 — masked local header
    public void An_encrypted_entry_is_W8008_and_exit_three(int generalPurposeFlags)
    {
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with
            {
                ExtraFlags = (ushort)generalPurposeFlags,
            });

        InvalidContainerException exception = Should.Throw<InvalidContainerException>(() =>
        {
            using ResourceGovernor governor = GuardedRun.Governor();
            Open(container, governor).Dispose();
        });

        exception.Fault.Code.ShouldBe(SecurityWarnings.UnsupportedZipFeature);
        exception.Fault.ExitCode.ShouldBe(3);
        exception.Message.ShouldContain("encrypted entry");
    }

    [Fact]
    public void An_unsupported_compression_method_is_W8008()
    {
        // Method 93 is Zstandard: a real method, and one Rendlio does not read.
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with { ForgedCentralMethod = 93 });

        Should.Throw<InvalidContainerException>(() =>
        {
            using ResourceGovernor governor = GuardedRun.Governor();
            Open(container, governor).Dispose();
        }).Fault.Code.ShouldBe(SecurityWarnings.UnsupportedZipFeature);
    }

    [Fact]
    public void More_entries_than_the_cap_is_W8002_and_exit_four()
    {
        byte[] container = ZipBuilder.Build(
        [
            .. Enumerable.Range(0, 12).Select(i => ZipEntrySpec.Text($"xl/p{i}.xml", "<p/>")),
        ]);

        ResourceLimitException exception = Should.Throw<ResourceLimitException>(() =>
        {
            using ResourceGovernor governor = GuardedRun.Governor(ResourceLimits.Defaults with { MaxZipEntries = 10 });
            Open(container, governor).Dispose();
        });

        exception.Kind.ShouldBe(LimitKind.ZipEntries);
        exception.Fault.Code.ShouldBe(SecurityWarnings.TooManyZipEntries);
        exception.Fault.ExitCode.ShouldBe(4);
        exception.Message.ShouldContain("12 entries");
    }

    [Fact]
    public void A_forged_local_header_size_is_W8007_and_exit_three()
    {
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>", ZipMethod.Stored) with
            {
                ForgedLocalCompressedSize = 999,
            });

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);

        InvalidContainerException exception =
            Should.Throw<InvalidContainerException>(() => package.OpenPart(package.Parts[0]));
        exception.Fault.Code.ShouldBe(SecurityWarnings.LocalHeaderMismatch);
        exception.Fault.ExitCode.ShouldBe(3);
    }

    [Fact]
    public void A_forged_local_header_crc_is_W8007()
    {
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with { ForgedLocalCrc = 0xDEAD_BEEF });

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);

        Should.Throw<InvalidContainerException>(() => package.OpenPart(package.Parts[0]))
            .Fault.Code.ShouldBe(SecurityWarnings.LocalHeaderMismatch);
    }

    [Fact]
    public void An_entry_inflating_past_the_ratio_cap_is_W8004_and_exit_four()
    {
        byte[] bomb = new byte[2 * 1024 * 1024];
        Array.Fill(bomb, (byte)'A');
        byte[] container = ZipBuilder.Build(new ZipEntrySpec("xl/sharedStrings.xml", bomb));

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);

        ResourceLimitException exception =
            Should.Throw<ResourceLimitException>(() => package.OpenPart(package.Parts[0]));
        exception.Kind.ShouldBe(LimitKind.CompressionRatio);
        exception.Fault.Code.ShouldBe(SecurityWarnings.CompressionRatioExceeded);
        exception.Fault.ExitCode.ShouldBe(4);
    }

    [Fact]
    public void A_highly_compressible_part_under_the_one_megabyte_floor_is_not_a_bomb()
    {
        // FS-12 §3.1 step 5's floor exists for exactly this: a small, very compressible part
        // is what a real sharedStrings table looks like.
        byte[] compressible = new byte[512 * 1024];
        Array.Fill(compressible, (byte)'A');
        byte[] container = ZipBuilder.Build(new ZipEntrySpec("xl/sharedStrings.xml", compressible));

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);

        using MemoryStream bytes = package.OpenPart(package.Parts[0]);
        bytes.Length.ShouldBe(compressible.Length);
    }

    [Fact]
    public void An_entry_over_the_per_entry_cap_is_W8013_and_exit_four()
    {
        byte[] content = new byte[64 * 1024];
        Array.Fill(content, (byte)'A');
        byte[] container = ZipBuilder.Build(new ZipEntrySpec("xl/big.xml", content));

        using ResourceGovernor governor = GuardedRun.Governor(
            ResourceLimits.Defaults with { MaxEntryUncompressed = 1024 });
        using GuardedPackage package = Open(container, governor);

        ResourceLimitException exception =
            Should.Throw<ResourceLimitException>(() => package.OpenPart(package.Parts[0]));
        exception.Kind.ShouldBe(LimitKind.EntryUncompressed);
        exception.Fault.Code.ShouldBe(SecurityWarnings.EntryUncompressedExceeded);
        exception.Fault.ExitCode.ShouldBe(4);
    }

    [Fact]
    public void Parts_totalling_past_the_total_cap_are_W8003_and_exit_four()
    {
        // The total is a run-scoped counter, so no single part need be over its own cap.
        byte[] content = new byte[4096];
        Array.Fill(content, (byte)'A');
        byte[] container = ZipBuilder.Build(
        [
            .. Enumerable.Range(0, 6).Select(i => new ZipEntrySpec($"xl/p{i}.xml", content)),
        ]);

        using ResourceGovernor governor = GuardedRun.Governor(
            ResourceLimits.Defaults with { MaxUncompressedTotal = 10_000 });
        using GuardedPackage package = Open(container, governor);

        ResourceLimitException exception = Should.Throw<ResourceLimitException>(() =>
        {
            foreach (OpcPart part in package.Parts)
            {
                package.OpenPart(part).Dispose();
            }
        });

        exception.Kind.ShouldBe(LimitKind.UncompressedTotal);
        exception.Fault.Code.ShouldBe(SecurityWarnings.UncompressedTotalExceeded);
    }

    [Fact]
    public void A_file_over_the_size_cap_is_W8001_and_exit_four()
    {
        byte[] container = HostileFileFactory.BuildBenign();

        ResourceLimitException exception = Should.Throw<ResourceLimitException>(() =>
        {
            using ResourceGovernor governor = GuardedRun.Governor(
                ResourceLimits.Defaults with { MaxFileSizeBytes = 16 });
            Open(container, governor).Dispose();
        });

        exception.Kind.ShouldBe(LimitKind.FileSize);
        exception.Fault.Code.ShouldBe(SecurityWarnings.FileTooLarge);
        exception.Fault.ExitCode.ShouldBe(4);
    }

    [Fact]
    public void A_file_on_disk_is_size_checked_before_it_is_opened_for_reading()
    {
        string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xlsx");
        File.WriteAllBytes(path, HostileFileFactory.BuildBenign());
        try
        {
            using ResourceGovernor governor = GuardedRun.Governor(
                ResourceLimits.Defaults with { MaxFileSizeBytes = 16 });

            Should.Throw<ResourceLimitException>(() => GuardedPackage.Open(path, governor))
                .Kind.ShouldBe(LimitKind.FileSize);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_truncated_archive_is_refused_rather_than_guessed_at()
    {
        byte[] truncated = HostileFileFactory.BuildBenign()[..40];

        Should.Throw<InvalidContainerException>(() =>
        {
            using ResourceGovernor governor = GuardedRun.Governor();
            Open(truncated, governor).Dispose();
        }).Fault.ExitCode.ShouldBe(3);
    }

    [Fact]
    public void A_multi_disk_archive_is_W8008()
    {
        byte[] container = HostileFileFactory.BuildBenign();

        // Forge the EOCD's "number of this disk" field, the last 22 bytes' offset 4.
        container[^18] = 1;

        Should.Throw<InvalidContainerException>(() =>
        {
            using ResourceGovernor governor = GuardedRun.Governor();
            Open(container, governor).Dispose();
        }).Message.ShouldContain("multi-disk");
    }

    [Fact]
    public void A_forward_only_stream_is_refused_because_offsets_cannot_be_honoured()
    {
        using ResourceGovernor governor = GuardedRun.Governor();
        using var forwardOnly = new ForwardOnlyStream(HostileFileFactory.BuildBenign());

        Should.Throw<ArgumentException>(() => GuardedPackage.Open(forwardOnly, governor));
    }

    [Fact]
    public void The_walk_writes_nothing_to_the_file_system()
    {
        // FS-12 §3.7 and threat T1: input content is never extracted, so a hostile part name
        // has nowhere to land.
        using var sandbox = new CurrentDirectorySandbox("rendlio-guard-");

        Should.Throw<InvalidContainerException>(() =>
        {
            using ResourceGovernor governor = GuardedRun.Governor();
            using GuardedPackage package = Open(HostileFileFactory.Build(HostileFileFactory.ZipSlip), governor);
        });

        sandbox.ShouldBeEmpty();
    }

    [Fact]
    public void A_forged_negative_zip64_entry_count_is_refused_rather_than_escaping_as_a_framework_exception()
    {
        // Review round 1, High: a 64-bit count is a raw read of attacker bytes, so it can be
        // negative. The entry-count cap compares against a positive limit and let it through to
        // the list allocation, which threw ArgumentOutOfRangeException — a fail-open, because the
        // caller sees neither guard exception and so writes no report and returns no exit 3/4.
        byte[] container = ZipBuilder.BuildWithForgedZip64EntryCount(
            -1,
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>"));

        InvalidContainerException exception = Should.Throw<InvalidContainerException>(() =>
        {
            using ResourceGovernor governor = GuardedRun.Governor();
            Open(container, governor).Dispose();
        });

        exception.Fault.Code.ShouldBe(SecurityWarnings.UnsupportedZipFeature);
        exception.Fault.ExitCode.ShouldBe(3);
        exception.Message.ShouldContain("negative entry count");
    }

    [Fact]
    public void The_same_archive_with_an_honest_zip64_entry_count_opens()
    {
        // The negative-count test above has to fail for the count and not for the ZIP64 framing
        // it is wrapped in, so the identical archive with a truthful count is the control.
        byte[] container = ZipBuilder.BuildWithForgedZip64EntryCount(
            1,
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>"));

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);

        package.Parts.Select(static p => p.Name).ShouldBe(["xl/workbook.xml"]);
    }

    [Fact]
    public void An_entry_whose_data_is_not_a_deflate_stream_is_refused_as_W8014_and_exit_three()
    {
        // Every structural check passes and DeflateStream then throws InvalidDataException,
        // which OpenPart does not declare and no report entry would name. FS-12 §3.1 step 5
        // gives this its own code, settled by OPEN-7.
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with
            {
                RawPayload = [0xDE, 0xAD, 0xBE, 0xEF, 0x11, 0x22, 0x33, 0x44],
            });

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);

        InvalidContainerException exception =
            Should.Throw<InvalidContainerException>(() => package.OpenPart(package.Parts[0]));
        exception.Fault.Code.ShouldBe(SecurityWarnings.UndecodableEntryData);
        exception.Fault.ExitCode.ShouldBe(3);
        exception.Message.ShouldContain("xl/workbook.xml");
    }

    [Fact]
    public void An_entry_that_decodes_short_of_its_declared_size_is_refused_as_W8014()
    {
        // §3.1 step 5's length clause. A payload that is a *valid* deflate stream of fewer bytes
        // than the entry declares is not an error to any decoder — the loop reads to
        // end-of-stream and stops — so before this clause the walk handed the engine a part three
        // quarters short and filed no report entry at all. That silence is what made W8014's
        // published "or truncated" false, and FS-00 §7 a defect in its own right.
        byte[] declared = new byte[4096];
        Array.Fill(declared, (byte)'a');
        byte[] produced = new byte[1024];
        Array.Fill(produced, (byte)'a');

        byte[] container = ZipBuilder.Build(
            new ZipEntrySpec("xl/workbook.xml", declared) with { RawPayload = Compress(produced) });

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);

        InvalidContainerException exception =
            Should.Throw<InvalidContainerException>(() => package.OpenPart(package.Parts[0]));
        exception.Fault.Code.ShouldBe(SecurityWarnings.UndecodableEntryData);
        exception.Fault.ExitCode.ShouldBe(3);
        exception.Message.ShouldContain("xl/workbook.xml");
    }

    [Fact]
    public void An_entry_that_decodes_past_its_declared_size_is_refused_as_W8014()
    {
        // The other direction, and why step 5's rule is equality rather than a floor: the
        // declared size is what the per-entry cap is pre-checked against, so an entry that
        // declares 16 bytes and produces 4 KiB has already slipped past that pre-check. Both
        // numbers sit far below every cap here, so nothing else in the walk would stop it.
        byte[] declared = new byte[16];
        Array.Fill(declared, (byte)'a');
        byte[] produced = new byte[4096];
        Array.Fill(produced, (byte)'a');

        byte[] container = ZipBuilder.Build(
            new ZipEntrySpec("xl/workbook.xml", declared) with { RawPayload = Compress(produced) });

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);

        Should.Throw<InvalidContainerException>(() => package.OpenPart(package.Parts[0]))
            .Fault.Code.ShouldBe(SecurityWarnings.UndecodableEntryData);
    }

    [Fact]
    public void A_counter_breach_is_reported_ahead_of_a_length_mismatch_in_the_same_entry()
    {
        // §3.1 step 5's Ordering clause, third leg. It promises that a counter breach is always
        // reported ahead of a length mismatch in the same entry — W8013/W8003/W8004, never W8014.
        // SEC/total-bomb pins the W8003 leg and SEC/entry-bomb the W8013 leg; both of those
        // entries do lie about their size while breaching a cap. The ratio guard's leg had
        // nothing: every ratio test in this file and SEC/ratio-bomb alike declares truthfully, so
        // none of them can tell whether the guard inside the read loop or the comparison after it
        // answers first.
        //
        // The two halves differ only in whether the produced count clears the ratio guard's 1 MiB
        // floor, so the control is what makes this about precedence rather than about the guard:
        // the same lie is W8014 when no counter fires, and W8004 when one does.
        byte[] declared = new byte[64 * 1024];
        Array.Fill(declared, (byte)'A');

        byte[] overTheFloor = new byte[2 * 1024 * 1024];
        Array.Fill(overTheFloor, (byte)'A');

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage bomb = Open(
            ZipBuilder.Build(
                new ZipEntrySpec("xl/sharedStrings.xml", declared) with { RawPayload = Compress(overTheFloor) }),
            governor);

        ResourceLimitException breach =
            Should.Throw<ResourceLimitException>(() => bomb.OpenPart(bomb.Parts[0]));
        breach.Kind.ShouldBe(LimitKind.CompressionRatio);
        breach.Fault.Code.ShouldBe(SecurityWarnings.CompressionRatioExceeded);
        breach.Fault.ExitCode.ShouldBe(4);

        // The control: under the floor the ratio is not consulted at all, so the entry reaches its
        // end and the identical lie is answered by the length comparison instead.
        byte[] underTheFloor = new byte[512 * 1024];
        Array.Fill(underTheFloor, (byte)'A');

        using ResourceGovernor quiet = GuardedRun.Governor();
        using GuardedPackage truncated = Open(
            ZipBuilder.Build(
                new ZipEntrySpec("xl/sharedStrings.xml", declared) with { RawPayload = Compress(underTheFloor) }),
            quiet);

        InvalidContainerException mismatch =
            Should.Throw<InvalidContainerException>(() => truncated.OpenPart(truncated.Parts[0]));
        mismatch.Fault.Code.ShouldBe(SecurityWarnings.UndecodableEntryData);
        mismatch.Fault.ExitCode.ShouldBe(3);
    }

    [Fact]
    public void A_stored_entry_that_lies_about_its_length_never_reaches_step_5_at_all()
    {
        // Why step 5's length clause is a Deflate rule in practice, asserted rather than argued.
        // Nothing decodes a Stored entry, so if the clause were that branch's only guard a
        // mismatch there would be unreportable — there is no InvalidDataException to fall back
        // on. It is not: APPNOTE requires a Stored entry's two sizes to be equal, and the
        // directory reader enforces that when it reads the record, so a Stored entry that
        // declares 4 KiB over a 1 KiB range is refused before any part is opened, under W8008 and
        // not W8014. That guard had no test of its own; it is what makes the clause unreachable
        // on this branch, since step 6 also proves the data range lies inside the file, and
        // reading a range of exactly CompressedSize == UncompressedSize bytes cannot come up
        // short. If this test ever starts reporting W8014, the guard above it has gone.
        byte[] declared = new byte[4096];
        Array.Fill(declared, (byte)'a');

        byte[] container = ZipBuilder.Build(
            new ZipEntrySpec("xl/workbook.xml", declared, ZipMethod.Stored) with
            {
                RawPayload = declared[..1024],
            });

        using ResourceGovernor governor = GuardedRun.Governor();
        InvalidContainerException exception =
            Should.Throw<InvalidContainerException>(() => Open(container, governor));

        exception.Fault.Code.ShouldBe(SecurityWarnings.UnsupportedZipFeature);
        exception.Fault.ExitCode.ShouldBe(3);
        exception.Message.ShouldContain("stored entry with mismatched sizes");
    }

    [Fact]
    public void An_entry_that_declares_nothing_and_produces_nothing_still_opens()
    {
        // The zero boundary of step 5's clause, from the legitimate side, and the only place the
        // suite opens an empty part at all. A zero-length entry is not a directory marker —
        // IsDirectoryEntry needs the trailing slash — so it reaches Inflate and meets the new
        // comparison as 0 against a declared 0. Nothing else pins that: the clause is the first
        // code to compare produced against declared, and the obvious later hardening ("a part
        // that produced no bytes is damaged") would refuse this container. Both methods, because
        // Deflate still has two payload bytes to read here while Stored has an empty data range,
        // so the two arrive at bytesOut = 0 by different routes.
        foreach (ZipMethod method in new[] { ZipMethod.Deflate, ZipMethod.Stored })
        {
            byte[] container = ZipBuilder.Build(new ZipEntrySpec("xl/media/empty.bin", [], method));

            using ResourceGovernor governor = GuardedRun.Governor();
            using GuardedPackage package = Open(container, governor);

            using MemoryStream bytes = package.OpenPart(package.Parts[0]);
            bytes.Length.ShouldBe(0, method.ToString());
        }
    }

    /// <summary>Raw deflate bytes, the way a ZIP entry stores them.</summary>
    private static byte[] Compress(byte[] content)
    {
        var compressed = new MemoryStream();
        using (var deflate = new System.IO.Compression.DeflateStream(
            compressed,
            System.IO.Compression.CompressionLevel.SmallestSize,
            leaveOpen: true))
        {
            deflate.Write(content, 0, content.Length);
        }

        return compressed.ToArray();
    }

    [Fact]
    public void A_damaged_entry_and_an_unsupported_feature_do_not_share_a_code_or_a_message()
    {
        // The whole substance of OPEN-7: an operator reading the report has to be able to tell
        // "this container is damaged" from "Rendlio declines to read this container", because
        // the first is fixed by fetching an intact copy and the second never is. Overloading
        // W8008 made both arrive as the same code under a message naming only the second.
        byte[] damaged = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with
            {
                RawPayload = HostileFileFactory.UndecodableDeflatePayload.ToArray(),
            });
        byte[] unsupported = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with { ForgedCentralMethod = 12 });

        using ResourceGovernor damagedGovernor = GuardedRun.Governor();
        using GuardedPackage damagedPackage = Open(damaged, damagedGovernor);
        InvalidContainerException damagedFault = Should.Throw<InvalidContainerException>(
            () => damagedPackage.OpenPart(damagedPackage.Parts[0]));

        using ResourceGovernor unsupportedGovernor = GuardedRun.Governor();
        InvalidContainerException unsupportedFault =
            Should.Throw<InvalidContainerException>(() => Open(unsupported, unsupportedGovernor));

        damagedFault.Fault.Code.ShouldBe(SecurityWarnings.UndecodableEntryData);
        unsupportedFault.Fault.Code.ShouldBe(SecurityWarnings.UnsupportedZipFeature);
        damagedFault.Fault.Code.ShouldNotBe(unsupportedFault.Fault.Code);

        // Both still end the run the same way — damage is not a tunable quantity (FS-12 §5).
        damagedFault.Fault.ExitCode.ShouldBe(3);
        unsupportedFault.Fault.ExitCode.ShouldBe(3);

        // W8008's published message names encryption, multi-disk and compression method. That
        // parenthetical is only true now that the damaged case has its own row.
        damagedFault.Message.ShouldNotContain("encryption");
        damagedFault.Message.ShouldContain("damaged");
    }

    [Fact]
    public void A_zip64_extra_field_carrying_only_the_offset_is_read_at_the_right_position()
    {
        // Review round 1, Medium: the extra field holds only the placeholdered values, so an
        // offset-only record (what a producer writes past 4 GB) put the offset in the slot a
        // positional reader took for the uncompressed size — rejecting a conformant archive.
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with { Zip64OffsetInExtra = true });

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);

        using MemoryStream bytes = package.OpenPart(package.Parts[0]);
        Encoding.UTF8.GetString(bytes.ToArray()).ShouldBe("<w/>");
    }

    [Fact]
    public void A_zip64_offset_only_archive_reads_the_same_way_ZipArchive_reads_it()
    {
        // Parity check: the point of the fix is that Rendlio accepts what the platform's own
        // reader accepts, so the two are compared on the identical bytes.
        byte[] container = ZipBuilder.Build(
            ZipEntrySpec.Text("xl/workbook.xml", "<w/>") with { Zip64OffsetInExtra = true });

        using var archive = new System.IO.Compression.ZipArchive(
            new MemoryStream(container, writable: false),
            System.IO.Compression.ZipArchiveMode.Read);
        archive.Entries.Select(static e => e.FullName).ShouldBe(["xl/workbook.xml"]);

        using ResourceGovernor governor = GuardedRun.Governor();
        using GuardedPackage package = Open(container, governor);
        package.Parts.Select(static p => p.Name).ShouldBe(["xl/workbook.xml"]);
    }

    private sealed class ForwardOnlyStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        public override bool CanSeek => false;
    }
}
