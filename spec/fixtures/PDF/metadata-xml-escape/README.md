# PDF/metadata-xml-escape

**Exercises:** FS-07 §7 row 1 (the XMP metadata packet) and row 2 (DocInfo ↔ XMP consistency for
Title) over a title carrying the three characters XML text content has to escape — `&`, `<` and `>`.
**Feature:** `F-PDF-metadata`.
**Owning FS section:** FS-07 §9 (metadata), §7 rows 1–2 (the packet and its agreement with DocInfo),
§8.2 (the ids inside the same packet).

## Intent

One page, two ops, and **the page is not the subject** — the metadata is. What this fixture pins is
that a document whose `IrMeta.Title` is an ordinary spreadsheet name comes out with a packet an XMP
consumer can parse and a `dc:title` that says what DocInfo says.

The title is `Profit & Loss <Q3> — Umsätze`, and every part of it is doing work:

| part | what it separates |
|---|---|
| `&` | four bytes longer escaped (`&amp;`), so the packet cannot be corrected in place — this is what makes the rewrite a splice with a restated `/Length` rather than ADR-001 Addendum A §A.4's fixed-offset technique |
| `<` and `>` | three bytes each. `>` needs escaping only inside `]]>`; it is escaped anyway, because a rule with an exception is a rule that gets the exception wrong |
| `—` and `ä` | multi-byte UTF-8. The packet is UTF-8 and the escape's arithmetic is over **bytes**, so a title whose character count and byte count differ is what shows the two were not confused |
| the whole thing | a name a real workbook has. FS-07 §9 makes `/Title` either `IrMeta.Title` verbatim or the input filename stem, so `Profit & Loss.xlsx` is an ordinary input and not an adversarial one |

**Why a fixture and not only unit rows.** `Fs07DeterminismTests` asserts the escape over titles
handed to the emitter directly, which is where the interesting shapes live (a title that spells its
own closing tag, one that spells an id element, one the packet does not carry — for either of
FS-07 §7's two reasons, which are not the same claim). What only a fixture
buys is the **cross-platform** half: `expected.pdf.sha256` is one committed constant that the
Windows run and the Ubuntu run each assert against, so an escape that produced different bytes on
the two — a length computed in characters on one and bytes on the other, say — is a red rather than
a difference nobody looks at. `Fs07DoubleRunGateTests` discovers this directory by the act of it
existing; nothing lists it.

## Inside the page

Two `fillRect` ops on a 216 × 144 pt page: an opaque white background (PNG has no intrinsic one —
FS-07 §10.2, and the raster this page would be compared against needs it) and one blue rectangle
inset 24 pt on both axes. Deliberately the smallest page that satisfies the emitter-fixture contract
(`Rendlio.Ir.Tests.EmitterFixtureInputTests` requires pages, and pages with ops), because a page
that carried more would invite a reader to look for the subject in it.

## What is asserted, and by what

| claim | where |
|---|---|
| the packet parses as XML and its `dc:title` is this file's `meta.title` | `Fs07DoubleRunGateTests.The_metadata_packet_of_the_emission_is_well_formed_XML` — over the discovered set, so this row and every other fixture's are the same assertion |
| two emissions are byte-identical | `Fs07DoubleRunGateTests.Two_emissions_are_byte_identical` |
| the bytes are the same on win-x64 and linux-x64 | `expected.pdf.sha256`, asserted by `Emission_matches_the_committed_cross_platform_digest` on each platform against **this file** — never against the other run. `spec/fixtures/TXT/subset-determinism/README.md` states why a cross-OS compare has to be a committed constant rather than a comparison of two runs |
| the same bytes under a comma-decimal culture | `Fs07InvarianceTests.Every_fixture_emitted_under_a_comma_decimal_culture_matches_its_committed_digest` |
| every xref offset lands on its own object header after the splice | `Fs07DoubleRunGateTests.The_emission_is_a_PDF_a_reader_can_walk`, through `PdfFile` — a reader this front does not share (ADR-001 Addendum A §A.6 instruction 8) |
| its `PdfA2b` emission is ISO 19005-2 conformant | `tools/verapdf-gate/verapdf-gate.ps1` over `artifacts/pdf-a2b/<tfm>/`, which holds the whole discovered set — a second reader's verdict rather than this front's own, which is the point of it |

## The two gaps this section used to record, and why both are closed

Kept as the history of the constant below rather than deleted: a README that quietly stops naming a
limitation reads exactly like one whose limitation was never there. Both were closed by RE-690, in
the commit that re-pinned the digest.

**It is a PDF/A-2b document now, and veraPDF is what says so.** FS-07 §7 row 1 also requires
`pdfaid:part=2` and `pdfaid:conformance=B`, which the packet PdfSharp generated carried nowhere —
ADR-001 Addendum A §A.5 recorded that and assigned it to criterion 1's owner together with the
`/Producer` entry. That owner has taken both: `PdfXmp.Packet` builds the packet from `PdfDocMeta`
and `PdfBytes.ReplaceMetadataPacket` splices it in, so this fixture's `PdfProfile.PdfA2b` emission
carries the `pdfaid` description and `tools/verapdf-gate` validates it at **zero failed rules**.
Every fixture is in that set rather than a declared subset — `PdfEmission.Emit(id, PdfA2b)` emits
each discovered one, so §7's "every PdfA2b fixture" is every fixture there is. `PDF/a2b-verapdf`
stays the fixture *written* for that verdict; this one is carried into it by the act of existing.

**The digest below is still over the `Pdf17` emission**, which is the profile FS-07 §8's double-run
acceptance is about and the one every other fixture's constant is over too. The two emissions of
this fixture differ by the `pdfaid` description alone — 3126 bytes against 3315 — so validating the
PDF/A profile does not move this file, and the veraPDF verdict is not a second pin on these bytes.

**`/Producer` is FS-07 §9's value in this file now.** The emitter hands `Rendlio Sheets 0.0.0` over,
PdfSharp reserves the entry and overwrites it with its own name, and
`PdfSharpEmitter.RewriteProducer` takes it back after the save through `PdfBytes.ReplaceRange` — the
one-region form of the splice above. DocInfo's `/Producer` and the packet's `pdf:Producer` both read
`Rendlio Sheets 0.0.0`, and both reach the packet through the same `AppendEscaped` the title does,
so a Producer carrying one of the three characters needs no refusal and there is none. The only
string PdfSharp still writes under its own name is the trailer comment
`% Created with PDFsharp 6.2.0 (CORE) under .NET 8.0` — outside every dictionary, inert, and filed
as a tier-2 deviation rather than repaired here.

## Provenance of the digest

Taken from a clean run of `tests/Rendlio.Render.Pdf.Tests` on this tree and re-taken on Ubuntu
through `tools/linux-gate/linux-gate.ps1 engine` before being committed. It is a function of the
committed `input.ir.json`, `PdfEmission`'s deterministic metadata (FS-07 §8.1's pinned instant and
the stand-in document id that type's remarks describe), the pinned PdfSharp version and the in-tree
Flate of FS-07 §8.4 — so it moves when any of those does, and a move is a finding rather than a
value to re-bless.
