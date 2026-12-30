# ADR-015 — FS-07 §8.4's Flate is written in this repository, not taken from the platform

**Status:** accepted (`src/Rendlio.Render.Pdf/{IFlate,PinnedFlate}.cs` and, since Addendum A,
`src/Rendlio.Ir/{PinnedDeflate,FlateSettings,DeflateEncoder,HuffmanCode,DeflateBitWriter}.cs`)
**Context:** FS-07 §8.4 (pinned in-tree Flate, level 6, default strategy, identical bytes across
OS/architecture), FS-07 §8 acceptance, FS-07 §2 ADR-001 swap criterion 2 (determinism),
ADR-001 Addendum A §A.6 instruction 7 (streams handed to PdfSharp already deflated),
FS-00 §3 R4 (determinism is a product feature), FS-00 §5 (TFMs; licence policy; vendored assets),
`docs/DEVELOPMENT.md` §5 (dependency and vendoring record) and §6 (platform-sensitivity gate)

## Decision

**The compressor behind FS-07 §8.4 is first-party code in `src/Rendlio.Render.Pdf`.** It is a
complete RFC 1951 deflate encoder inside an RFC 1950 zlib wrapper — roughly 800 lines across six
files — reached through one seam, `IFlate`, whose only implementation is `PinnedFlate.Instance`.

**No dependency is added and none is vendored.** There is no new `PackageReference`, no
`spec/dependency-policy.json` row, no `vendoredAssets` component, no SBOM entry and no provenance
manifest, because there is no third-party component: `tools/licence-gate` has nothing new to see.
That is a consequence of the decision and not a way around the policy — §B.3 says why a third-party
managed deflate was rejected on its merits before the record was ever a consideration.

**The code is written from RFC 1951 and RFC 1950.** No code from Aspose, GemBox, Syncfusion,
IronPDF or any other non-permissive project was read, ported or paraphrased. Where the encoder
matches zlib's *behaviour* it does so because the format leaves no choice (canonical codes, the
alphabets, the block forms); where it matches zlib's *tuning* it does so because FS-07 §8.4 names
level 6, and `FlateSettings` records the four numbers that phrase stands for, with that citation on
them.

---

## A. The measurement

**Instrument.** A console probe over four buffers, run on win-x64 directly and on linux-x64 through
`tools/linux-gate/linux-gate.ps1 -Probe` in `mcr.microsoft.com/dotnet/sdk:10.0`, at both of the
frameworks `src/Directory.Build.props` makes every library ship. The probe **is not committed**, for
ADR-001 Addendum A §A.1's reason and no other — it is a throwaway instrument, and everything it
established that has to keep holding is now an assertion in
`tests/Rendlio.Render.Pdf.Tests/Fs07FlateDeterminismTests.cs`. §D rebuilds it.

**The corpus is four buffers and they are the ones in the tree.**
`tests/Rendlio.Render.Pdf.Tests/FlateCorpus.cs` generates exactly these, and pins each by digest, so
this table and that file cannot drift apart:

| buffer | bytes | SHA-256 | what it is |
|---|---|---|---|
| `content` | 102 728 | `3f91f515e1cdabd54a2b35a7062d19c182b7b0d722ce1093b1b9c2104f613838` | a page content stream — 220 banded rows of rules, fills and text-showing runs, in raw operator text |
| `icc` | 3 144 | `4fab8ad9ad2f621fcd15a23ba1154e7460c89183c2cd2efb937213a9b07be93e` | an ICC profile's shape — 128-byte header, nine-entry tag table, high-entropy payloads |
| `tiny` | 44 | `62cf6cd642198b84452e0bf79b94c903e49b71bac86bf77e173d1976d42d4970` | one text object, the small stream every document has |
| `empty` | 0 | `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855` | no stream at all |

`Hello world` is deliberately not among them. The two shapes that matter to a PDF are long runs of
ASCII operator text and a structured binary blob, and a compressor's divergences show up in the
match finder and the block chooser, neither of which has anything to do on eleven bytes.

**Runtimes, exactly.** .NET 10.0.11 and .NET 8.0.30 on both platforms — SDK 10.0.400, Ubuntu
24.04.4 in the container, Windows 11 26200 on the host. The two frameworks are the same patch level
on both operating systems, which is what makes the win↔linux comparison a comparison of platforms
rather than of builds.

### A.1 `System.IO.Compression` — the reading

`DeflateStream`/`ZLibStream` is a native zlib-ng carried by the runtime. Four cells per buffer —
{win-x64, linux-x64} × {net8.0, net10.0} — at `CompressionLevel.Optimal`.

**Two units, and they are six bytes apart.** The first table is the **raw deflate payload**
(`DeflateStream`, no wrapper), because that is where a divergence lives. The second is the **framed
zlib stream** (`ZLibStream`) — the same payload plus RFC 1950's two-byte header and four-byte
Adler-32 — and it is the unit `IFlate.Compress` returns and the unit §A.2 is in. Row-against-row
across the two is a six-byte error every time; the `empty` row is the tell, since a zlib stream
cannot be zero bytes. §A.3 compares in the framed unit only.

Raw deflate payload:

| buffer | win net10.0 | linux net10.0 | win net8.0 | linux net8.0 |
|---|---|---|---|---|
| `content` | 8 673 `42e7e468…` | 8 673 `42e7e468…` | 8 821 `45672159…` | **8 511 `07528856…`** |
| `icc` | 3 081 `3050b7e9…` | 3 081 `3050b7e9…` | 3 085 `72e1fbeb…` | **3 083 `efc07544…`** |
| `tiny` | 46 `bf90a81f…` | 46 `bf90a81f…` | 43 `0cd41d5e…` | 43 `0cd41d5e…` |
| `empty` | 0 bytes | 0 bytes | 2 bytes | 2 bytes |

Framed zlib stream, same instrument, same run:

| buffer | win net10.0 | linux net10.0 | win net8.0 | linux net8.0 |
|---|---|---|---|---|
| `content` | 8 679 `36fb96fb…` | 8 679 `36fb96fb…` | 8 827 `aae91c75…` | **8 517 `ce332850…`** |
| `icc` | 3 087 `b52a6cb0…` | 3 087 `b52a6cb0…` | 3 091 `bb1a4406…` | **3 089 `9ff7dd4c…`** |
| `tiny` | 52 `804b35c7…` | 52 `804b35c7…` | 49 `2d0b2b70…` | 49 `2d0b2b70…` |
| `empty` | 0 bytes | 0 bytes | 8 `aca503de…` | 8 `aca503de…` |

The framing costs exactly six bytes wherever there is a payload to frame, and the `empty` column is
where that stops being arithmetic: on net10.0 `ZLibStream` writes **nothing at all** for empty input
— not a header, not a final block, not a checksum — while on net8.0 it writes the eight-byte
minimum. The net8.0 `icc` cell is worth its own glance: on linux the platform's framed output is
3 089 bytes, the same *length* as this encoder's, and a different sequence.

Three findings, in order of how much they matter:

1. **On net8.0 the output differs between win-x64 and linux-x64.** The content stream is 310 bytes
   and one digest apart; the ICC profile is two bytes and one digest apart. That is FS-07 §8.4's
   "identical bytes across OS/architecture" failing, on a framework this assembly ships, on the
   buffer shape a PDF is mostly made of. It is also ADR-001 swap criterion 2 — "any byte-level
   nondeterminism … not controllable from our layer" — with the emphasis on the last clause: the
   divergence is inside a native library the runtime carries, and nothing in the emitter layer
   reaches it.
2. **The output moves with the runtime version, on both platforms.** Every row differs between
   net8.0 and net10.0, and `empty` differs structurally rather than incidentally: net8.0 emits a
   2-byte empty deflate block and net10.0 emits nothing at all. A PDF's bytes would then depend on
   which framework a consumer's host resolved.
3. **"Level 6" is not expressible on net8.0 at all.** `ZLibCompressionOptions` — the only way to ask
   for an explicit level and strategy rather than the three-value `CompressionLevel` enum — is
   net9.0+. On net10.0 explicit level 6 and `CompressionLevel.Optimal` agree byte-for-byte in every
   cell, so `Optimal` *is* level 6 there; on net8.0 there is nothing to compare and nothing to set.

Finding 1 alone settles the question. Findings 2 and 3 are why the question does not come back:
even restricted to net10.0, where the platform compressor does hold still across the two operating
systems today, §8.4 would be satisfied by coincidence and re-decided by whoever bumps the runtime.

### A.2 `PinnedFlate` — the reading

The same four cells, over the same four buffers, running the code that ships:

| buffer | win net10.0 | linux net10.0 | win net8.0 | linux net8.0 |
|---|---|---|---|---|
| `content` | 8 562 `5b4e84e6…` | same | same | same |
| `icc` | 3 089 `057f2de5…` | same | same | same |
| `tiny` | 49 `2d0b2b70…` | same | same | same |
| `empty` | 8 `aca503de…` | same | same | same |

This table is the framed zlib stream, the same unit as §A.1's second table. One value per buffer,
across both operating systems and both frameworks. Every output also round-trips through
`ZLibStream`'s decompressor — the runtime's own inflater — back to the input, on all four cells.

Two of the rows land on bytes zlib itself produces: `tiny` (49 `2d0b2b70…`) and `empty`
(8 `aca503de…`) are byte-identical to what net8.0's `ZLibStream` at `CompressionLevel.Optimal`
writes, on both operating systems — read the net8.0 columns of §A.1's framed table against this one.
That is corroboration and not a target — nothing here promises byte-compatibility with zlib, and
§B.4 says why it must not.

### A.3 Size, since it will be asked

Framed against framed, against the platform's **net10.0** output, which is the one that at least
holds still across the two operating systems. None of §A.1's raw numbers appear here:

| buffer | ours | platform, framed | difference |
|---|---|---|---|
| `content` | 8 562 | 8 679 | **117 bytes smaller** |
| `icc` | 3 089 | 3 087 | **2 bytes larger** |
| `tiny` | 49 | 52 | **3 bytes smaller** |
| `empty` | 8 | 0 | no comparison exists |

`empty` has none because net10.0's `ZLibStream` writes nothing at all for an empty input, which is
not a zlib stream at any length; eight bytes is the floor, and they are the same eight net8.0's
`ZLibStream` writes. Measured against net8.0 instead of net10.0 the sign flips on the one row that
carries any weight — `content` is 8 562 against 8 517, i.e. 45 bytes **larger** — while `tiny` and
`empty` are byte-identical rather than different at all.

The differences are noise at the scale FS-07 §12's budget works at, and compression is explicitly
**not** this front's size lever — W7001 and the 50 MB budget belong to the size-budget child.

---

## B. Why this rather than the alternatives

### B.1 Use the platform compressor and pin its bytes by assertion

This is the path §8.4 would have taken had the measurement come back clean: keep
`DeflateStream`, and add a byte-pinned test over a fixed corpus so a runtime bump reddens where
somebody can read it rather than in a fixture nobody can explain. It is a good design and it is
unavailable, for one reason: **there is no single constant to pin.** On net8.0 the win-x64 and
linux-x64 outputs differ, so the pin would need a value per platform — and a test that asserts a
different expectation per platform has stopped being a cross-compare and become two independent
change detectors, which is precisely what `spec/fixtures/TXT/subset-determinism`'s README explains
is worth nothing.

### B.2 Ship only net10.0

The platform compressor agrees across operating systems there. Rejected: FS-00 §5 makes every
library multi-target `net8.0;net10.0`, so this is a normative change to the architecture module made
in order to accommodate a compressor — and it would leave finding 2 untouched, so the next runtime
bump re-opens the same question with the workaround already spent.

### B.3 Vendor a third-party managed deflate

The permissive candidates exist (SharpZipLib is MIT, and there are MIT ports of zlib to C#), and the
route is the one FS-00 §5 and `docs/adr/011-bundled-fonts-carlito-caladea.md` lay out: an ADR, a
`spec/dependency-policy.json` entry, a CycloneDX component through `licence-gate sbom-merge`,
attribution headers preserved. Rejected on three counts, none of them about the licence:

1. **It meets "managed" and not "pinned in-tree".** The bytes would be a property of a package
   version, so §8.4's guarantee would rest on a lock file and a third party's release notes rather
   than on this repository. That is a weaker version of the problem finding 2 already describes.
2. **It enters the dependency closure of a package we ship.** `Rendlio.Sheets` is packable at M4;
   a `PackageReference` here becomes a transitive dependency of every consumer, for a few hundred
   lines of a fully specified format. ADR-001 Addendum A §A.7 is the standing reminder of what an
   unexamined transitive graph costs this repository.
3. **The record would be larger than the thing recorded.** A provenance manifest, an SPDX id, a
   licence-text copy, an SBOM component and a dependabot row, to avoid writing RFC 1951 — which is
   16 pages, is frozen, and has an authoritative decoder in the box to check the work against.

### B.4 Reimplement zlib byte-for-byte

Explicitly not done, and it matters that it is stated. Matching zlib's output exactly would mean
matching its match-finder heuristics, its block-splitting decisions and its length-limited Huffman
repair — a promise about someone else's code that this repository cannot keep and that FS-07 §8.4
never asks for. §8.4 asks for one thing: the same input gives the same bytes everywhere. What "level
6, default strategy" buys is that the *effort* is a stated, reviewable setting rather than an
accident, and `FlateSettings` is where it is stated.

---

## C. What holds it in place

| Guard | Where | What it catches |
|---|---|---|
| Byte pins over the four buffers | `Fs07FlateDeterminismTests.Every_corpus_buffer_compresses_to_its_pinned_bytes` | any change to the match finder, the block chooser, the Huffman construction or the tie-break |
| The corpus's own digests | `Fs07FlateDeterminismTests.The_corpus_is_the_one_the_ADR_measured` | a generator edited underneath the pins, which would otherwise make them vacuous |
| Round-trip through `ZLibStream`'s decompressor | `FlateEncoderTests` — 14 cases including the window edge, a 258-byte match, incompressible input, every length around both block bounds, a megabyte of one byte, and two real committed files | a stream that is stable and *wrong* |
| Kraft-sum completeness on adversarial frequencies | `HuffmanCodeTests` — Fibonacci weights, one dominant symbol over 19, power-law spreads | the silent failure a clamp-and-shuffle depth limiter has: an incomplete code no decoder accepts |
| The seam | `Fs07FlateContractTests` | a second compressor reached directly, and the machinery going public |
| A poisoned pool | `Fs07FlateDeterminismTests.A_poisoned_pool_never_reaches_the_output` | the encoder's rented hash tables being read before the constructor refills them with `-1`, which would make an output depend on what compressed before it |
| The tables staying rented | `Fs07FlateDeterminismTests.Compressing_a_stream_does_not_allocate_the_encoders_tables_again` | a return to two large-object allocations per PDF stream — and, by the failure message, the tempting "fix" of shrinking the hash table, which would move every pinned byte |
| Both shipped frameworks | `tests/Rendlio.Render.Pdf.Tests` targets `net8.0;net10.0` | a TFM-conditional path through the encoder. Measured: a `#if NET8_0` that changes the zlib header reddens three tests on the net8.0 leg and none on net10.0 |
| The Linux leg | `pwsh -File tools/linux-gate/linux-gate.ps1 engine` | the platform half of the claim, before the branch is handed on |

**The pinned table lives in exactly two places** — `Fs07FlateDeterminismTests.Pinned` and §A.2 above
— and a deliberate encoder change moves both, in the same commit, with the Linux leg re-run before
either is believed. The test's failure message says so.

**The pins run on both frameworks, and that is not a formality.** The whole reason this encoder
exists is a divergence §A.1 measured on net8.0 and not on net10.0, so a suite that ran only on
net10.0 would be blind on exactly the framework that decided the question. `spec/test-assemblies.json`
carries a floor per framework accordingly.

### C.1 What this does *not* settle

**The emitter still has to route through the seam.** ADR-001 Addendum A §A.6 instruction 7 measured
the mechanism — streams handed to PdfSharp already deflated, with `/Filter /FlateDecode` set by us
and `Options.NoCompression = true` — and the arrangement works. But having `IFlate` available
satisfies nothing on its own: an emitter that lets PdfSharp compress a stream produces a PDF whose
bytes are PdfSharp's, and §8.4 is unmet however good this encoder is. That is a constraint the
emitter children inherit, and it is now stated in `IFlate`'s own remarks as well as here.

**FS-07 §8.1–§8.3 are untouched.** Dates, `/ID` and object traversal order are the determinism
child's.

**Streaming is not offered.** `IFlate.Compress` takes the whole buffer and returns the whole result,
because that is the shape a PDF stream object has: its `/Length` is written next to it. A stream
larger than memory is a different problem and it is not one FS-07 has.

---

## D. Rebuilding the probe

Six files linked from `src/Rendlio.Render.Pdf` into a two-TFM console project — `IFlate`,
`PinnedFlate`, `FlateSettings`, `DeflateEncoder`, `HuffmanCode`, `DeflateBitWriter` — plus a
`Program.cs` that builds the four buffers of §A, prints `SHA-256` and length for `PinnedFlate` and
for `DeflateStream`/`ZLibStream` at `CompressionLevel.Optimal` and at explicit level 6, and inflates
each of its own outputs back through `ZLibStream`. `<TargetFrameworks>net8.0;net10.0</TargetFrameworks>`,
a copy of the repository's `global.json` beside it so the SDK resolves the same, and
`-p:RendlioSrc=<path to src/Rendlio.Render.Pdf>` to point the links.

The Linux leg passes it to `linux-gate` as a `-Probe` command that base64-decodes the two probe
files into `/tmp`, builds against `/work/src/Rendlio.Render.Pdf`, runs the net10.0 output, installs
the 8.0 runtime with `dotnet-install.sh` (the SDK image carries only 10.0), and runs the net8.0
output. `cp: cannot create regular file '/usr/share/dotnet/dotnet': Text file busy` in that log is
the installer writing over the binary the container is running; `Installation finished successfully`
follows it and the run proceeds.

Since Addendum A the four encoder files and `PinnedDeflate` are linked from `src/Rendlio.Ir`.

---

## Addendum A, 2026-12-29 — the encoder moves to `Rendlio.Ir`

A cropped, turned or recoloured picture is a payload the layout stage writes (FS-03 §14.1), and it is
held until the document is written. As a PNG of stored blocks it held every sample: forty crops of one
flat 10-megapixel PNG, a workbook of 4 KB, took 1,999 MB. Compressed they take 287 MB. The runtime's
compressor is no answer, for §A's reasons: the payload is in an `--emit-ir` golden and its digest in
the report.

So the RFC 1951 files moved, unchanged but for their namespace, to `src/Rendlio.Ir`, which both
`Rendlio.Layout` and `Rendlio.Render.Pdf` refer to. `PinnedDeflate.CompressZlib` is their one public
method; `IFlate` and `PinnedFlate` stay where FS-07 §8.4 has them and call it. No byte of a PDF moved:
the pins of `Fs07FlateDeterminismTests` hold as they were.

**The speed, measured the same day on one computer:** 30 MB of flat samples in 0.18 s, a screenshot of
6.9 MB in 0.12 s, a photograph of 6.0 MB in 0.17 s. That is less than the decode in front of it.

**The transcode of a BMP, a GIF or a TIFF still stores its blocks.** It writes one payload for a part,
not one for a crop, and its bytes are pinned in the fixtures.
