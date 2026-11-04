using System.Globalization;
using System.Text;
using Rendlio.Ir;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <see cref="OutputProtocol.WriteIrFile"/> — the writer behind FS-10 §2's <c>--emit-ir</c>, whose
/// form is FS-08 §8's and whose write discipline is FS-12 §10.4's.
/// </summary>
/// <remarks>
/// <para>
/// The convert path has no display list to give it yet — <c>Rendlio.Layout</c> publishes
/// <c>ILayoutEngine</c> with no implementation — so this suite drives it with a hand-built
/// <see cref="DocumentIr"/>, which is exactly what the <c>IR/</c> fixtures already do for the
/// serializer itself (FS-08's Fixtures table: "their input <em>is</em> a hand-authored display
/// list"). What is asserted here is not the canonical form, which is
/// <c>Rendlio.Ir.Tests</c>' subject, but the three things the *file* has to be true of: it goes
/// through the one serializer FS-08 §6 admits, it is refused rather than written when FS-08 §7
/// fails, and it lands temp-then-rename.
/// </para>
/// </remarks>
public sealed class OutputProtocolIrFileTests
{
    /// <summary>SHA-256 of the empty byte string — this document has no workbook behind it.</summary>
    private const string EmptySha256 =
        "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    [Fact]
    public void The_bytes_written_are_the_canonical_serializer_s_own()
    {
        using var scratch = new ScratchDirectory();
        string path = Path.Combine(scratch.Path, "out.ir.json");

        OutputProtocol.WriteIrFile(path, Minimal());

        File.ReadAllBytes(path).ShouldBe(
            IrJson.WriteUtf8(Minimal()),
            "FS-08 §6 makes Rendlio.Ir's the ONLY serializer used by tests, the CLI --emit-ir flag "
            + "and the harness — a second one here would make every golden-file diff meaningless.");
    }

    [Fact]
    public void The_file_is_utf8_without_a_bom_and_ends_in_one_newline()
    {
        using var scratch = new ScratchDirectory();
        string path = Path.Combine(scratch.Path, "out.ir.json");

        OutputProtocol.WriteIrFile(path, Minimal());
        byte[] bytes = File.ReadAllBytes(path);

        // FS-08 §6: "JSON, UTF-8, no BOM, \n line endings"; §6.1 rule 1: "The file ends with
        // exactly one trailing \n". Asserted on the bytes on disk rather than on the string the
        // serializer returned, because a stream writer picking up an encoding preamble or the
        // host's line ending is a defect only the file can show.
        bytes.Take(3).ShouldNotBe([(byte)0xEF, (byte)0xBB, (byte)0xBF], "FS-08 §6 forbids a BOM.");
        bytes[^1].ShouldBe((byte)'\n');
        bytes[^2].ShouldNotBe((byte)'\r', "FS-08 §6 fixes LF endings on every host.");
        Encoding.UTF8.GetString(bytes).ShouldContain("\"irVersion\": \"1.0\"");
    }

    [Fact]
    public void Two_writes_of_one_document_are_byte_identical()
    {
        using var scratch = new ScratchDirectory();
        string first = Path.Combine(scratch.Path, "a.ir.json");
        string second = Path.Combine(scratch.Path, "b.ir.json");

        OutputProtocol.WriteIrFile(first, Minimal());
        OutputProtocol.WriteIrFile(second, Minimal());

        File.ReadAllBytes(second).ShouldBe(
            File.ReadAllBytes(first),
            "FS-08 §6: given the same document, two serializations are byte-identical (FS-00 §3 R4).");
    }

    [Fact]
    public void A_document_that_fails_FS08_section_7_is_refused_and_leaves_no_file()
    {
        using var scratch = new ScratchDirectory();
        string path = Path.Combine(scratch.Path, "out.ir.json");

        // A text op naming a font the table has not got — FS-08 §7's UnknownFontId row.
        DocumentIr invalid = Minimal() with
        {
            Pages =
            [
                new IrPage(
                    200.0,
                    100.0,
                    [
                        new IrTextOp(
                            FontId: 7,
                            SizePt: 11.0,
                            Rgba: 0x000000FFu,
                            XPt: 12.0,
                            YBaselinePt: 24.5,
                            Dir: IrTextDirection.Ltr,
                            Unicode: "x",
                            Glyphs: [new IrGlyph(53, 6.0, 0.0, 0.0)]),
                    ]),
            ],
        };

        InvalidOperationException failure =
            Should.Throw<InvalidOperationException>(() => OutputProtocol.WriteIrFile(path, invalid));

        failure.Message.ShouldContain(
            nameof(IrValidationErrorCode.UnknownFontId),
            Case.Sensitive,
            "FS-08 §7 gives every finding a JSON path and a code so one run tells a producer "
            + "everything that is wrong; a message that named neither would be unactionable.");

        Directory.EnumerateFileSystemEntries(scratch.Path).ShouldBeEmpty(
            "FS-08 §7 calls an invalid display list an engine bug, exit 5 — and a file a reader "
            + "would take for canonical IR is the one thing that must not survive it. The partial "
            + "is gone too, which is FS-12 §10.3.");
    }

    [Fact]
    public void The_write_is_temp_then_rename_and_leaves_no_partial_behind()
    {
        using var scratch = new ScratchDirectory();
        string path = Path.Combine(scratch.Path, "out.ir.json");

        OutputProtocol.WriteIrFile(path, Minimal());

        File.Exists(PartialOutputScope.PartialPathFor(path)).ShouldBeFalse(
            "FS-12 §10.4 writes every output temp-then-rename, so a reader never sees a "
            + "half-written one and no .rendlio-partial sibling survives a successful write.");
        Directory.EnumerateFiles(scratch.Path).Select(Path.GetFileName).ShouldBe(["out.ir.json"]);
    }

    [Fact]
    public void An_existing_file_at_the_destination_is_replaced()
    {
        using var scratch = new ScratchDirectory();
        string path = Path.Combine(scratch.Path, "out.ir.json");
        File.WriteAllText(path, "stale");

        OutputProtocol.WriteIrFile(path, Minimal());

        File.ReadAllText(path).ShouldNotBe(
            "stale",
            "a diagnostic a user asks for twice must describe the second run, not the first.");
    }

    [Fact]
    public void A_null_document_is_refused()
    {
        Should.Throw<ArgumentNullException>(() => OutputProtocol.WriteIrFile("out.ir.json", null!));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void The_file_is_byte_identical_under_any_current_culture(string culture)
    {
        using var scratch = new ScratchDirectory();
        string invariant = Path.Combine(scratch.Path, "invariant.ir.json");
        string localised = Path.Combine(scratch.Path, "localised.ir.json");

        OutputProtocol.WriteIrFile(invariant, Minimal());

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // Self-check, the one Rendlio.Ir's culture suite makes for the same reason: this
            // project opts out of InvariantGlobalization, and if that ever stopped being true the
            // culture below would silently be the invariant one and the comparison would hold for
            // no reason at all.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldNotBe(
                "1.5",
                $"'{culture}' did not take — the assertion below would then be vacuous.");

            OutputProtocol.WriteIrFile(localised, Minimal());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        // FS-00 §3 R4, on the bytes the file really has. de-DE writes a coordinate as `6,4172` and
        // ar-SA can select Arabic-Indic digits, so a write path that ever formatted a number
        // against the current culture would give two machines two different --emit-ir dumps of one
        // document — and this is a file people diff. Asserted here as well as on the serializer
        // (Rendlio.Ir's own culture suite) because the defect this catches is the *file* step: a
        // switch to a text writer, or an encoding picked up from the host, changes nothing the
        // serializer can see.
        File.ReadAllBytes(localised).ShouldBe(File.ReadAllBytes(invariant));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("out.ir.json" + PartialOutputScope.PartialSuffix)]
    public void A_path_the_output_protocol_cannot_use_is_an_argument_error(string irPath)
    {
        // FS-12 §10.1's temp path is the final path plus a fixed suffix, so a destination that
        // already carries the suffix would name its own temp file. Refused as a caller contract
        // rather than as a write failure, which is the distinction IrDestination.IsWriteFailure
        // turns on: ArgumentException there means a bug, not a path the user should check.
        Should.Throw<ArgumentException>(() => OutputProtocol.WriteIrFile(irPath, Minimal()));
    }

    [Fact]
    public void A_null_path_is_refused()
    {
        Should.Throw<ArgumentNullException>(() => OutputProtocol.WriteIrFile(null!, Minimal()));
    }

    [Fact]
    public void A_temp_path_the_protocol_cannot_create_fails_as_a_write_and_leaves_no_document()
    {
        using var scratch = new ScratchDirectory();
        string path = Path.Combine(scratch.Path, "out.ir.json");
        Directory.CreateDirectory(PartialOutputScope.PartialPathFor(path));

        // The other failure mode a caller has to be able to tell apart from an invalid display
        // list. FS-12 §10.1 deletes any leftover temp file before writing, and a directory in the
        // way is one of the three cases PartialOutputScope.Write documents for
        // UnauthorizedAccessException — the pair IrDestination.IsWriteFailure classes as "at the
        // destination", where the InvalidOperationException of an FS-08 §7 finding is an engine
        // bug, exit 5.
        Should.Throw<UnauthorizedAccessException>(() => OutputProtocol.WriteIrFile(path, Minimal()));

        File.Exists(path).ShouldBeFalse(
            "FS-12 §10.4 promotes a temp file only once it is whole, so a write that never got "
            + "that far leaves the destination untouched.");
    }

    /// <summary>
    /// One page, one fill, one text run — the smallest document that exercises a font table, a
    /// glyph run and the number rules at once.
    /// </summary>
    private static DocumentIr Minimal() => new(
        IrJson.IrVersion,
        new IrMeta("0.0.0", EmptySha256, Deterministic: true, Title: null),
        [new IrFont(0, "Carlito", 400, Italic: false, EmptySha256)],
        [],
        [
            new IrPage(
                200.0,
                100.0,
                [
                    new IrFillRectOp(new IrRect(0.0, 0.0, 200.0, 100.0), 0xFFFFFFFFu),
                    new IrTextOp(
                        FontId: 0,
                        SizePt: 11.0,
                        Rgba: 0x000000FFu,
                        XPt: 12.0,
                        YBaselinePt: 24.5,
                        Dir: IrTextDirection.Ltr,
                        Unicode: "Rendlio",
                        Glyphs: [new IrGlyph(53, 6.4172, 0.0, 0.0)]),
                ]),
        ]);

    /// <summary>A directory of its own, so "nothing was written" is a statement about all of it.</summary>
    private sealed class ScratchDirectory : IDisposable
    {
        internal string Path { get; } = Directory.CreateTempSubdirectory("rendlio-emit-ir-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
