# ADR-001: M1 PDF emitter = PdfSharp 6.2 behind IPdfEmitter

**Status:** accepted · 2026-10-01 · Deciders: steering group (pending signature)

## Context
Rendlio needs PDF 1.7 + PDF/A-2b output with embedded subset fonts, deterministic bytes, and veraPDF-clean conformance (FS-07). Building a bespoke PDF writer is significant effort; PdfSharp 6.2 is MIT-licensed and actively maintained. The alpha gate (G1, week 8) rewards shipping speed.

## Decision
The IR→PDF emitter is an interface (`IPdfEmitter`, FS-07 §1). The M1 implementation uses **PdfSharp 6.2 (MIT)**. All engine code targets the interface; nothing outside `Rendlio.Render.Pdf` references PdfSharp.

## Swap triggers (evaluated at M4)
Build our own emitter if any of: (a) PDF/A-2b conformance gaps vs veraPDF that PdfSharp cannot close; (b) output bytes cannot be made deterministic; (c) font-subsetting quality/control insufficient (extraction fidelity, size); (d) output size >2× budget on the corpus.

## Consequences
Fast alpha; a bounded, pre-priced exit; PdfSharp quirks must not leak above the interface (any PdfSharp-specific workaround lives in the emitter project only).

---

## Addendum A — FS-07 OPEN-1: criteria 2 and 3, measured

**Status:** measured · 2026-10-30 · RE-667 · **criteria 2 and 3 only.** Criteria 1, 4 and 5 are
untouched here and keep their own instruments (veraPDF, the corpus size report, the 500-page
benchmark).

**Every criterion number in this addendum is a row of FS-07 §2's table, not an item of the lettered
list above.** The two are not the same list and the reader has to be told which one is meant: the
Swap-triggers paragraph above has **four** lettered entries, (a)–(d), and FS-07 §2 has **five**
numbered rows — so "criterion 5", the performance trigger, resolves against nothing on this page.
Two further disagreements between them are worth knowing while resolving a number, and neither is
this addendum's to reconcile: the size trigger is "(d) output size >2× budget on the corpus" here
and ">1.5× a reference hand-rolled emitter prototype" in FS-07 §2 row 4, and the review point is
"evaluated at M4" here and "end of M2" there. FS-07 §2 is the normative text (FS-00's preamble), and
§A.3 and §A.4 quote each criterion's FS-07 wording verbatim so the two verdicts stand on their own
whatever happens to the numbering.

**This is an in-file addendum, not a new ADR number, and every future one belongs here too.**
FS-07 §2's review checkpoint says the outcome is "recorded as an ADR-001 addendum" and FS-07 OPEN-1
cites the same phrase, so the record has to be reachable from the identifier those two sentences
name. A new number would be a *new* decision record — `AdrNumberingTests` treats each file as one
claim on one number — and would leave "the ADR-001 addendum" pointing at nothing. Successors are
`## Addendum B`, `C`, … in this file, each dated and each naming the criteria it closes.

**Spelling:** prose says **PdfSharp**, matching the ADR body above and FS-07 §2. `PDFsharp` appears
only where it is a literal — the NuGet package id, and strings the library itself wrote into a file.
Both spellings on this page are deliberate; do not sweep one into the other.

### A.1 What was measured, and with what

The instrument is a console probe — five source files, `PDFsharp` and a project reference to
`Rendlio.Text` — and **it is deliberately not committed.** §A.7 is why: a project anywhere in this
repository that references PdfSharp reds the dependency gate, and the only edits that would quiet
it are a structural decision this spike does not get to make. So the probe was built, run on both
platforms, and left out of the tree; §A.8 says how to rebuild it, and the numbers below are what it
printed.

It builds a one-page document the way FS-07 §2 says an emitter will: content streams generated as
raw operator text, PdfSharp supplying object, xref and serialisation infrastructure, and **no
PdfSharp drawing type touched at all** — no `XFont`, no `XGraphics`. The font is assembled by hand
as a Type0/CIDFontType2 with `Identity-H`, a `FontFile2` stream, a `CIDSet` and a `ToUnicode` CMap.

The payload is not a stand-in. It is the real FS-06 §11 subset of
`spec/fixtures/TXT/subset-determinism`, produced by the shipped `Rendlio.Text.FontSubsetter`, and
the probe throws rather than emit anything if it does not match the fixture's two pinned constants
first:

| what | value |
|---|---|
| subset bytes | 23 460 |
| subset SHA-256 | `21a2eb36df3841987dd8dcf7ca1967790ec872faa76aa1b9e0b959656f013908` |
| FS-06 §11.5 tag | `LWTDKV` |
| retained gids | 0, 2, 67, 2007 (of `maxp.numGlyphs` = 2783) |

That payload is what makes the reading mean something: it carries the three properties a PDF
library could plausibly choke on — unused `glyf` records left **empty at their original ids**
(§11.3), **no hinting programs and therefore no `fpgm`/`prep`/`cvt `** (§11.2), and a composite
ligature whose components are retained but never drawn.

Five variants, each the previous one plus one more control: `Bare` (nothing), `Pinned` (FS-07
§8.1–§8.3 through the public API), `OurFlate` (+ §8.4: PdfSharp's compressor off, every stream
handed over already deflated by us), `OwnXmp` (+ our own XMP packet on the catalog's `/Metadata`),
`OwnXmpPdfA` (+ `PdfDocument.SetPdfA()`).

Both platforms ran the same IL: win-x64 directly, linux-x64 through `tools/linux-gate`'s `-Probe`
verb in `mcr.microsoft.com/dotnet/sdk:10.0`. PdfSharp 6.2.0.0 on both. The probe also referenced
`SkiaSharp.NativeAssets.Linux.NoDependencies` and `HarfBuzzSharp.NativeAssets.Linux`, without which
the Linux leg cannot run at all: neither package's nuspec brings a Linux satellite, so the first
shaping call throws `DllNotFoundException` out of a static constructor. That is measured, not
assumed — it is what the leg did before those two lines were added.

### A.2 The measurement

**Arm 1 — two emissions in one process.** Every variant differs, and always in the same place: the
XMP metadata object PdfSharp generates for itself, at its `xmpMM:DocumentID` and
`xmpMM:InstanceID`, which are freshly random per save. `Bare` additionally differs in the trailer's
`/ID` and in `/CreationDate`. Nothing else moves — the lengths are equal in every row.

**Arm 1, second column — after a length-preserving rewrite of the `uuid:` literals.** `Pinned`,
`OurFlate`, `OwnXmp` and `OwnXmpPdfA` become **byte-identical**. `Bare` does not (its `/ID` is still
random). So the two uuids are the *only* nondeterminism once §8.1–§8.2 are applied.

**Arm 2 — a second process, and `de-DE` and `tr-TR`, with the culture set before any PdfSharp type
is loaded.** After the same rewrite, every controlled variant reproduces exactly, and reproduces
**the same digest on both operating systems**:

| variant | win-x64 | linux-x64 | second process | `de-DE` | `tr-TR` |
|---|---|---|---|---|---|
| `Pinned` | `69931e53955741bdef4e040d058ffd700a83050c8064e55a4ead5216b6f6ab4f` | same | same | same | same |
| `OurFlate` | `cb16d111170275e88d45c93b1cb9d1895efc020874358f6404caea969e3205d6` | same | same | same | same |
| `OwnXmp` | `ba809129a5c57dc05e23b7a41fa4dec703d6682732c15788cd946d1ac7740fa5` | same | same | same | same |
| `OwnXmpPdfA` | `2178d3b30cea1e71aaf087df52cf676a4d9a3ef02a4605a202811c496615ce68` | same | same | same | same |
| `Bare` | random per save | random per save | differs | differs | differs |

`Pinned` is the row that carries PdfSharp's **own** Flate over the content stream, and it agrees
across the two operating systems — so PdfSharp's compressor is byte-stable here. That is one small
stream, not a licence to drop §8.4's in-tree implementation; it means §8.4 is a belt-and-braces
rule rather than a live defect.

The culture columns are a real reading and not a vacuous one: the probe (§A.8) sets
`InvariantGlobalization=false` against the repo-wide default, because under the default every
culture name resolves to the invariant culture and the arm would pass without testing anything.

**Arm 3 — the embedded font file against the subset it was handed.** The decisive row for
criterion 3:

| variant | `/FontFile2` filter | `/Length1` | embedded bytes vs `SubsetBytes` |
|---|---|---|---|
| `Bare` | none | 23 460 | **identical (23 460 bytes)** |
| `Pinned` | none | 23 460 | **identical** |
| `OurFlate` | `/FlateDecode` (ours) | 23 460 | **identical** |
| `OwnXmp` | `/FlateDecode` (ours) | 23 460 | **identical** |
| `OwnXmpPdfA` | `/FlateDecode` (ours) | 23 460 | **identical** |

Read back from the raw file bytes, not through PdfSharp's reader — a writer and a reader that share
an assumption can agree with each other and still be wrong about the file. PdfSharp does not
re-subset, does not re-order tables, does not touch `head.checkSumAdjustment`, and does not object
to empty `glyf` records at their original ids, **because it never parses the font at all**: nothing
in the emitter arrangement enters its font machinery. `/BaseFont` is `/LWTDKV+Carlito` verbatim in
every variant — PdfSharp composes no tag of its own.

**Arm 4 — what PdfSharp wrote around our objects.**

| field | reading |
|---|---|
| `/BaseFont` | ours, verbatim, all variants |
| `/Creator` | ours (`Rendlio Sheets`) once set; `PDFsharp 6.2.0 (www.pdfsharp.net)` when not |
| `/CreationDate`, `/ModDate` | ours, but spelled `D:20000101000000+00'00'`, **not** FS-07 §8.1's `D:20000101000000Z` |
| `/ID` | ours, both entries, from `Internals.FirstDocumentID`/`SecondDocumentID` |
| `/Producer` | **never ours.** Set it to `Rendlio Sheets 0.0.0` and the file carries `PDFsharp 6.2.0 (Original: Rendlio Sheets 0.0.0)`; leave it unset and it carries `PDFsharp 6.2.0` |
| catalog `/Metadata` | **never ours.** Writing our own packet and pointing the catalog at it leaves our object in the file, orphaned, and the catalog repointed at PdfSharp's. `SetPdfA()` does not change that |

**Arm 5 — object numbering and key order.** Objects are numbered 1…N in creation order and written
in that order; no renumbering, no free-list reuse, one xref section. Dictionary keys come out in
insertion order. Both are what FS-07 §8.3 needs, and both are ours to drive.

**Arm 6 — the xref table.** Intact before and after the uuid rewrite, checked by walking every
in-use entry and confirming its offset lands on its own `N 0 obj` header — 12, 13 or 19 entries
depending on the variant. This is what makes "length-preserving" a claim rather than a hope.

**Arm 7 — taking `/Producer` back.** A length-preserving rewrite of the literal string does work,
and it is measured rather than proposed: ISO 32000-1 §7.3.4.2's line continuation (`\` at end of
line contributes no characters) absorbs an even shortfall two bytes at a time, and one octal escape
(`\122` for `R`) carries an odd one. After the rewrite the file's length is unchanged, the xref is
intact, and a parser reads `Rendlio Sheets 0.0.0`. It only applies where PdfSharp's wrapped form is
*longer* than ours, which it is whenever a Producer is supplied at all — the `Bare` row, where
PdfSharp writes the shorter `PDFsharp 6.2.0`, has no length-preserving spelling. **One witness, not
two:** the value was read back with PdfSharp's own tokenizer, which established that the escapes
decode; a second reader has not seen it.

One trap for whoever writes that fixup: PdfSharp escapes the nested parentheses, so the saved value
is `(PDFsharp 6.2.0 \(Original: … \))`. A pattern of `\(([^)]*)\)` stops at the first escaped `\)`,
measures the body one character short, and leaves a stray `)` that no reader will parse. It is
`PdfBytes.ProducerLiteral` in the probe, with that comment on it.

### A.3 Verdict — criterion 3 (subsetting): **pass**

> *"Inability to honour the FS-06 §11 subset/tag contract byte-exactly" — measured on
> `TXT/subset-determinism`.*

Not triggered, and not triggered with a workaround either — **clean**. The subset bytes arrive in
the file unchanged, at the length we declared, under the tag we computed, on both platforms. The
contract's awkward properties (original glyph ids, empty records, dropped hinting) survive because
the arrangement FS-07 §2 already specifies keeps PdfSharp out of the font entirely.

### A.4 Verdict — criterion 2 (determinism): **pass with a named workaround in the emitter layer**

> *"Any byte-level nondeterminism (object ordering, stream encoding, xref) not controllable from
> our layer" — double-run byte-diff.*

The three things the criterion names by name — **object ordering, stream encoding, xref** — are all
controllable from our layer, and arms 5, 2 and 6 measure each one. What the criterion does not name,
and what the probe found, is a fourth: PdfSharp generates its own XMP packet at save time, with two
freshly random UUIDs, and neither the packet nor the catalog entry pointing at it can be displaced
through the public API.

It is *controllable from our layer* nonetheless, which is why this is a pass and not a fire. The
workaround has a name and a shape:

> **The uuid fixup.** In `EndDoc()`, after `PdfDocument.Save` and before the `byte[]` is returned:
> locate the object the catalog's `/Metadata` points at, take **that object's byte span alone**, and
> inside it replace the two `uuid:XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX` literals with the UUID FS-07
> §8.2 derives from `PdfDocMeta.DocumentId`. A `uuid:` literal is 41 characters whatever it holds, so
> the replacement moves no byte and every xref offset stays correct. **Assert that exactly two were
> replaced**, and assert the length is unchanged.
>
> **Two literals, one value, and that is quoted rather than inferred.** The packet carries
> `xmpMM:DocumentID` and `xmpMM:InstanceID`, and until RE-667 FS-07 §8.2 named only the first — so an
> instruction to write "the §8.2 UUID" into both would have cited that clause for a rule it did not
> contain, and a child would have implemented an inference believing it had read a requirement. §8.2
> now states both, and states that they are equal because a deterministic run has exactly one
> instance per document. Determinism forces the ids to be *derived*; it does not force them to be
> *equal*, so equality is §8.2's choice and §8.2 says so and says what would reverse it.
>
> Both assertions are load-bearing and neither substitutes for the other. The count is what bounds
> the sweep: the probe replaced across the whole file because the probe's document had nothing else
> that could match, and a shipped document does. FS-07 §9 makes `/Title` either `IrMeta.Title`
> verbatim **or the input filename stem**, both caller-controlled and both written as an
> uncompressed literal string in the same bytes a whole-file sweep would cross —
> `uuid:0123abcd-1234-1234-1234-0123456789ab.xlsx` is a legal filename on linux-x64 and an illegal
> one on Windows, which is `docs/DEVELOPMENT.md` §6's platform-split class exactly. A whole-file
> sweep would rewrite that Title, the length assertion would pass because the replacement is
> length-preserving, and the output would not be corrupt — it would be wrong. The length assertion
> catches a different failure, a replacement that is not the same size; the count catches this one.
>
> **Measured since, and the span did not keep the sweep off the title (RE-689, 2026-11-08).**
> PdfSharp's save-time packet echoes DocInfo `/Title` into `dc:title` *inside* the metadata object,
> ahead of both ids — read off the emitted bytes of `PDF/dash-strokes`, whose packet carries
> `<dc:title><rdf:Alt><rdf:li xml:lang="x-default">Dash strokes</rdf:li></rdf:Alt></dc:title>` beside
> its DocInfo `/Title (Dash strokes)`. A sweep bounded to that object's span therefore still reached
> `uuid:0123abcd-1234-1234-1234-0123456789ab.xlsx`, rewrote the packet's copy to the document id and
> reported three; an `EndDoc()` that refused a count other than two would have refused a legitimate
> document rather than kept its title. The fixup as landed anchors each replacement on the element
> text PdfSharp writes — `<xmpMM:DocumentID>uuid:` and `<xmpMM:InstanceID>uuid:` — replaces exactly
> the 36 characters after each, and throws out of `EndDoc()` when either anchor is absent or repeated
> or is not followed by a UUID and its closing tag. The count is then two by construction and stays
> exposed as a test hook; the length assertion is unchanged.
>
> **Measured beside it: PdfSharp writes the title into `dc:title` without XML-escaping it.** `&`,
> `<` and `>` arrive byte-for-byte (probed through `Info.Title` on the pinned 6.2.0, both frameworks;
> `"` and `'` need nothing, non-ASCII arrives as UTF-8). Two consequences. For criterion 2: a title
> that spells an anchor puts a second copy of it inside the object, and the fixup refused the
> document — threw out of `EndDoc()`, naming `/Title` — rather than guess which copy is the id.
> Outside criterion 2: a title carrying `&` or `<` leaves the packet not well-formed XML, which is a
> defect in the packet's *content*; RE-689 filed it as RE-943, depending on RE-689 so the two never
> edit `PdfBytes` at once.
>
> **RE-943 answered it, and the answer moved the first consequence too (2026-11-12).** *(Superseded
> as to mechanism by RE-690 — see "Criterion 1's owner has since taken the content decision" below:
> the packet is now this front's, `XmpPacket` is retired, and escaping is a property of the writer
> rather than a repair of PdfSharp's echoes. Every measurement in this paragraph stands; what
> changed is where the escape happens.)* The escaping
> was then the emitter's, in `XmpPacket`: each DocInfo string PdfSharp echoed is located by its
> element's own **opening** text — never by searching for the closing tag, which a title can spell
> (measured: a title of `</rdf:li></rdf:Alt></dc:title>` comes out as the opening text followed by
> exactly those characters) — checked against the string the emitter handed over, and replaced with
> its escaped form; the walk is left to right so a value spelling a *later* element's opening text
> cannot be mistaken for it. `pdf:Producer` is deliberately not in that table, because PdfSharp
> composes it around ours (arm 4) and modelling that wrapping is arm 7's trap; `BeginDoc` refuses a
> `Producer` carrying one of the three instead, and refuses any DocInfo string carrying a character
> XML 1.0 §2.2 admits no spelling for — and `#xD`, which §2.2 does admit and §2.11 normalises away
> only when it is written raw. FS-07 §7 states that second half as a **choice** not to emit `&#xD;`
> rather than as an impossibility, and FS-07 OPEN-17 carries it; do not read the clause before the
> dash as covering it. **Escaping changes length**, so §A.4's fixed-offset technique
> does not apply: `PdfBytes.ReplaceMetadataPacket` splices the corrected packet in with a restated
> stream `/Length`, every xref offset the change moved rewritten into the width its entry already
> has, and a new `startxref` — then walks the whole table to check each offset still lands on its
> own object header, which is arm 6's check applied where a splice needs it. **Displacing the packet
> instead was re-measured on the pinned version first, as this note's own instruction required, and
> it is still refused:** pointing the catalog's `/Metadata` at an object of our own leaves that
> object in the file orphaned and the catalog repointed at PdfSharp's, exactly as arm 4 found.
>
> **What that does to the "exactly once" refusal: it is unreachable from a `/Title`.** The escape
> runs before the id rewrite — on purpose, and `EndDoc` says so — so a title spelling
> `<xmpMM:DocumentID>uuid:` reaches the packet as `&lt;xmpMM:DocumentID&gt;uuid:`, which is not an
> anchor. The refusal itself is unchanged and still reachable for the reason it exists (a packet that
> repeats or omits an anchor for any other reason); `PdfBytesTests` reds it over synthetic packets and
> `Fs07DeterminismTests` now pins its *absence* for that title, re-measured rather than assumed. The
> count is still two by construction and `PdfSharpEmitter.UuidsReplaced` is still the hook.
> *(RE-690: that hook is now `UuidsVerified` — same count, same two values, read rather than
> written. Instruction 5's second amendment below carries why.)*
>
> **Measured after both: the fixup's reader closed the object's span by a keyword search, and the
> title reached that too (RE-689, 2026-11-12).** The reader closed the metadata object at the first
> `endobj` after its header. The object is a stream whose data is the packet, the packet carries
> `dc:title` ahead of both ids, and a title spelling `endobj` — `endobj.xlsx` is an ordinary
> filename — put the first occurrence of the word inside the stream: the span closed there, held
> neither anchor, and `EndDoc()` refused a legitimate document with a message blaming the packet's
> shape. As landed, the reader closes an object by its own syntax — the dictionary by its
> delimiters, then exactly the direct `/Length` its dictionary states (ISO 32000-1 §7.3.8.1), then
> `endstream`, then `endobj` — and refuses a file in which that is not what follows. Nothing a title
> can contain is consulted on the way; the PDF test assembly's rows that spell every structural
> keyword into the title (`endobj`, `endstream`, `stream`, `xref`, `trailer`, `startxref`, `%%EOF`,
> an object header, a reference) pin it.

It sits inside the emitter, which is exactly where this ADR's Consequences section requires a
PdfSharp-specific workaround to live: `EndDoc()` returns `byte[]` (FS-07 §1), so the seam above the
interface never sees it.

**Cost if it were ever withdrawn.** Without it, no two runs of the engine agree and the whole of
FS-07 §8 is unreachable — so the workaround is load-bearing, not cosmetic, and the M4 re-evaluation
should weigh it as such rather than as a quirk.

### A.5 What this addendum does **not** settle

> **Settled since, by the child this section names (RE-690, 2026-11-12).** The PDF/A child landed
> and took both entries back, together, as this section asked. `/Producer` and the XMP packet are
> now `src/Rendlio.Render.Pdf`'s: `PdfDocInfo` holds §9's Producer literal, `PdfXmp` writes the
> packet — `pdfaid` included, and without the empty `pdf:Keywords`, `dc:creator` and
> `dc:description` PdfSharp's own packet carried — and `PdfSharpEmitter.EndDoc` splices both after
> the save. **The size bound the last bullet below calls unmeasured was not measured: it was made
> unnecessary.** `PdfBytes.ReplaceRange` replaces a byte range of any length and repairs the
> cross-reference table for the difference — every offset in a single-section PDF is either a
> fixed-width xref entry or the integer after `startxref` — so the replacement packet does not have
> to fit the room PdfSharp's left. The repaired file is then walked entry by entry (arm 6's check,
> over every object rather than one) before it is returned.
>
> **And criterion 1 has its verdict, which this addendum could not give.** veraPDF 1.30.2 validates
> every `PdfProfile.PdfA2b` fixture emission at **0 failed rules**, in CI on every push
> (`tools/verapdf-gate`, `build.yml`). The instrument found one real defect on its first run, in
> FS-07 §7 row 6 rather than in anything this addendum measured — the `CIDSet` listed the retained
> gids where ISO 19005-2 §6.2.11.4.2 asks for every CID the font program defines — and FS-06 §11.6's
> handoff grew a `maxp.numGlyphs` member to close it. The bullets below are kept as the record of
> what that child faced.

`/Producer` and the XMP packet's *content* are FS-07 §9 and §7 rows 1–2 — criterion **1**'s
territory, whose instrument is veraPDF and whose owner is the PDF/A child. Nothing here is a
criterion-1 verdict. What the evidence does is narrow what that child faces:

- the packet PdfSharp writes carries **no `pdfaid`**, so PDF/A-2b identification is absent from the
  document the catalog points at, and writing a second packet does not fix it;
- `/Producer` disagrees with FS-07 §9 in every variant;
- both are reachable by the same length-preserving post-save technique (arms 6 and 7), but the XMP
  case is harder than the Producer case: the replacement packet must fit the room PdfSharp's packet
  left, and that room varies with the DocInfo fields, so it needs a bound before it can be relied
  on. **That bound has not been measured** — ~~and does not have to be~~, see below.

**The size bound is retired rather than measured — 2026-11-12, RE-943.** The third bullet priced the
XMP case on the assumption that the rewrite had to be length-preserving, which is where §A.4's
technique starts from. It does not: `PdfBytes.ReplaceMetadataPacket` splices the metadata object's
stream, restating the `/Length` its own dictionary carries, moving every xref offset the change
displaced and rewriting the pointer `startxref` holds, and then walking the whole table to check
each offset still lands on its object header. RE-943 landed that for the escaping half of row 1 —
the packet has to be *well-formed* before any `pdfaid` in it means anything — so criterion 1's owner
inherited a working splice rather than an unmeasured bound.

**Criterion 1's owner has since taken the content decision — RE-690.** The choice this paragraph
left open, "whether to add `pdfaid` to PdfSharp's packet or to replace the packet with one of ours",
is answered by the second: `src/Rendlio.Render.Pdf/PdfXmp.cs` writes the packet from `PdfDocMeta`
and `PdfBytes.ReplaceMetadataPacket` splices it in. Replacing meets four requirements by
construction that patching would have met by four edits anchored on a third party's spelling —
FS-07 §7 row 1's `pdfaid`, §9's three never-emitted fields (an empty `dc:creator` **is** emitted),
§9's `/Producer` inside the packet, and §8's "bytes a function of `PdfDocMeta`". The escaping half is
then a property of the writer rather than a correction applied after PdfSharp: `XmpPacket` is
retired with the raw echoes it existed to repair, and the two refusals it carried live on
`PdfXmp.RefuseAStringXmlCannotHold` — over every value the packet escapes rather than over the title
alone, which is RE-690's own review finding against the first version of this writer. The `/Producer` half is taken back by
`PdfBytes.ReplaceRange`, the one-region form of the same arithmetic — which is what this section
meant by assigning the two together.

If it turns out it cannot be relied on, the M1 response is the parent's rule and is scope-shaped —
a documented PDF/A-2b limitation plus a warning — never a silent workaround.

### A.6 Constraints the children inherit

Written as instructions, because they are.

1. **Do not enter PdfSharp's font machinery.** No `XFont`, no `XGraphics`, no `AddCharacters`. Build
   the Type0, the CIDFont, the descriptor, the `FontFile2`, the `CIDSet` and the `ToUnicode` as
   `PdfDictionary`/`PdfStream` objects and add them with `Internals.AddObject`. This is the single
   condition criterion 3's pass depends on; anything that draws text through PdfSharp voids the
   measurement above.
2. **`EmbedFont` writes `subsetBytes` verbatim, with `/Length1` = `subsetBytes.Length`.** Do not
   re-compress, re-order or "validate" them; do not recompute `head.checkSumAdjustment`. FS-06 §11
   owns those bytes end to end.
3. **`BaseFont` and `FontName` are `/{subsetTag}+{family}`, composed in exactly one place**, from
   `EmbedFont`'s `subsetTag` parameter. FS-06 §11.5's formula is not re-implemented on this side
   (FS-06 §11.6 is explicit that a tag derived twice is two tags).
4. **Create objects in FS-07 §8.3's traversal order and rely on nothing else.** Object numbers
   follow creation order and dictionary keys follow insertion order — measured, on both platforms —
   so §8.3 is satisfied by construction rather than by a post-pass.
5. **`EndDoc()` ends with the uuid fixup of §A.4, scoped to the `/Metadata` object's span.** It is
   not optional and it is not a nicety: no run of the engine is reproducible without it. Guard it
   with **both** of §A.4's assertions — exactly two replacements, and an unchanged length. The
   count is the one that keeps the sweep off a caller-controlled `/Title`.

   *Standing changed, not withdrawn (RE-690): the packet the fixup runs over is now this front's
   own (`PdfXmp`), written from `PdfDocMeta` with the ids already correct — so the instruction has
   become a **post-condition**: the file carries each id element exactly once and each holds §8.2's
   value. It is kept for that. It is the only check that reads the ids out of the finished bytes
   rather than out of the writer that produced them, which is instruction 8's rule applied to this
   front's own output. The title hazard the count guarded is gone by construction, because the packet
   is escaped — a title spelling an anchor reaches `dc:title` as `&lt;xmpMM:DocumentID&gt;` and is not
   one.*

   *And a post-condition has to **read**, which took a second correction inside RE-690 itself.
   The first version kept the fixup as a replacement over the now-correct packet, which wrote each
   value over itself — and **an overwrite cannot fail on a wrong id, it repairs one**. That left
   `PdfXmp`'s own id emission asserted by nothing: deriving the uuid from anything else produced a
   byte-identical file with every determinism, invariance and non-deterministic-mode assertion still
   green, because all of them read the ids back after the repair. Measured, not argued — putting that
   mutation in now reds 38 tests across the three classes, where before it reddened none.
   `PdfSharpEmitter.VerifyXmpIds` therefore calls `PdfBytes.VerifyXmpIdLiterals`, which locates both
   literals exactly as the replacement did and compares instead of copying;
   `PdfBytes.ReplaceXmpIdLiterals` is kept beside it because the repair is still the right operation
   over a packet this front did not write, and `PdfBytesTests` exercises it over exactly those. The
   emitter's hook is `UuidsVerified`, renamed from `UuidsReplaced` for the same reason.*

   *Measured otherwise since (RE-689, 2026-11-08): the title is also inside the packet, as
   `dc:title`, so the span did not keep a sweep off it and the count only reported the damage.
   Anchor each replacement on `<xmpMM:DocumentID>uuid:` and `<xmpMM:InstanceID>uuid:`, replace the
   36 characters after each, and refuse a packet that does not carry each anchor exactly once —
   PdfSharp does not XML-escape the title on its way into the packet, so a title can spell one.
   And close the span by the object's own syntax — its dictionary's direct `/Length`, then
   `endstream`, then `endobj` — never by the first `endobj` after the header: the title is inside
   the stream, so it reaches a keyword search too (2026-11-12). §A.4's closing notes carry all
   three measurements.*

   *And run the escaping of §A.4's fourth note FIRST (RE-943, 2026-11-12). It changes the packet's
   length, so it is a splice and this fixup is not; doing it first also makes "exactly once" a
   statement about PdfSharp's own elements, because a title that spelled an anchor arrives escaped
   and is no longer one. The refusal stays — a packet that repeats or omits an anchor for any other
   reason is still refused — but it is no longer reachable from a `/Title`, so do not read a
   surviving test of it as a title being declined.*
6. **Set `Info.CreationDate`/`ModificationDate` and `Internals.FirstDocumentID`/`SecondDocumentID`
   from `PdfDocMeta`** — all four land in the file unchanged. But note that FS-07 §8.1 asks for
   `D:20000101000000Z` and PdfSharp writes `D:20000101000000+00'00'`. The two denote the same
   instant and both are legal PDF dates; whoever implements §8.1 either takes the offset spelling
   into the clause or adds it to the same post-save fixup. **Decide it, do not let it default.**
7. **Streams may be handed over already deflated** with `/Filter /FlateDecode` set by us and
   `Options.NoCompression = true` — measured working, and the route FS-07 §8.4's in-tree Flate takes.
   PdfSharp's own compressor is byte-stable across win-x64 and linux-x64 on this input — but that
   is one small stream, and it is **not a licence to drop §8.4's in-tree implementation**, which is
   normative: "All streams compressed with a managed Flate implementation pinned in-tree". What
   the reading buys is that §8.4 is closing a hole nothing is currently falling through, not that
   the hole is imaginary.
8. **Anything read back out of a saved file is read out of the bytes.** Do not settle a question
   about what PdfSharp wrote by asking PdfSharp to read it.
9. **§A.7 is settled — read it, then write the `PackageReference`.** It was the first thing to do
   and it has been done (RE-823, 2026-11-06): the three pins moved out of the `apps/`-labelled
   groups, the six `Microsoft.Extensions.*` rows were widened onto the engine's six project
   directories and the two `System.*` ids were admitted, so the reference now reds nothing. Read
   the closing note there before you write it anyway — it says which projects the graph reaches
   (six at the ruling, a seventh since) and what each arrival costs.

### A.7 PdfSharp's mandatory transitives, and the containment ruling that admitted them

**Status: settled 2026-11-06 — option 1 of the three below, *move the pins*, applied under RE-823.**
Everything from here to the closing note is the spike's finding as it stood on 2026-10-30 and is
left as it was written; the ruling, the re-measurement it rests on and the edits it produced are the
closing note at the end of this section.

**This is the spike's largest finding and it is not one it went looking for.** Nothing in the tree
referenced PdfSharp before, so its transitive graph had never reached a lock file and the
dependency gate had never seen it. Adding the reference — to `tools/`, to `src/`, to `tests/`,
anywhere — produces this, immediately:

```
licence-gate: 7 error(s) — dependency policy violated
DEP003: 'System.Security.Cryptography.Pkcs' 8.0.1 has no entry in spec/dependency-policy.json
DEP008: 'Microsoft.Extensions.DependencyInjection' 10.0.11 is restricted to apps/… but appears in the dependency graph
DEP008: 'Microsoft.Extensions.DependencyInjection.Abstractions' …
DEP008: 'Microsoft.Extensions.Logging' …
DEP008: 'Microsoft.Extensions.Logging.Abstractions' …
DEP008: 'Microsoft.Extensions.Options' …
DEP008: 'Microsoft.Extensions.Primitives' …
```

PdfSharp 6.2.0's own nuspec depends on `Microsoft.Extensions.Logging` 8.0.1 and
`System.Security.Cryptography.Pkcs` 8.0.1 **in all three of its dependency groups** — `net6.0`,
`net8.0` and `netstandard2.0` — so neither can be declined, and central transitive pinning carries
the Extensions family to 10.0.11.

**The licence check itself is clean** (FS-00 §5 puts it here):

| package | version | licence | evidence |
|---|---|---|---|
| `System.Security.Cryptography.Pkcs` | 8.0.1 | MIT | nuspec: `license type=expression value=MIT`; authors Microsoft; projectUrl `https://dot.net/` |
| `Microsoft.Extensions.Logging` and its five companions | 10.0.11 | MIT | nuspec: `license type=expression value=MIT`; already recorded under ADR-010 |

All seven are MIT, inside FS-00 §5's allowed set. **The problem is containment, not licensing.**
The six Extensions rows are `projects-only` and scoped to Lane B; three of them are pinned across
**two** `apps/`-labelled `Directory.Packages.props` groups — `Logging.Abstractions` under
group since removed, `DependencyInjection` and `Logging` under *apps/playground-api +
apps/converter-worker* — whose labels both end *"(Lane B) — never referenced from `src/` or
`tests/`"*, and `LicenceGate.Tests.RealRepositoryTests.No_apps_only_pin_is_scoped_to_an_engine_directory`
enforces that
no such pin may name **any** directory outside `apps/`. So the two available edits cancel each
other: leave the rows alone and the gate fires DEP008; widen them and that test fires instead.
There is no third setting of the dial. Both were run — this is measured, not predicted.

**What has to be decided, by whoever owns ADR-009/ADR-010's containment rule:**

- Move the three pins out of the `apps/`-labelled group, accepting that a DI-and-logging stack is
  part of the engine's graph because the engine's PDF library needs it — and say so where the
  restriction is stated, rather than letting a lock file say it.
- Or note that the guard is stricter than the label it cites: the label bars `src/` and `tests/`,
  the guard bars everything outside `apps/`, and `tools/` is neither an engine directory nor a lane
  one. That gap would admit a probe. **It does not help `src/Rendlio.Render.Pdf`, which is the
  reference that actually matters**, so it is at most a convenience.
- Or treat it as ADR-001 evidence: a PDF library that cannot be taken without a logging stack and a
  PKCS#7 implementation is an argument the M4 swap review should hear, alongside criteria 1–5.

**This is not one of the five criteria firing.** None of them is about the dependency graph. It is a
cost that was invisible until something referenced the package, and it belongs in front of the same
review. It is also why the probe is not in the tree: quieting the gate would have meant making that
decision unilaterally, and hiding the graph from the gate would have been the silent workaround
this front's own rules forbid.

**Closing note — 2026-11-06 (RE-823): option 1, on a graph five times the size of the one above.**

The decision was taken as option 1, *move the pins*, on the reasoning the option itself states:
ADR-001's decision line is already "M1 PDF emitter = PdfSharp 6.2 behind IPdfEmitter", PdfSharp's
nuspec makes the DI/logging stack and PKCS#7 non-declinable in all three of its groups, so "PdfSharp
in M1" and "no `Microsoft.Extensions.*` in the engine graph" cannot both hold and the ADR chose the
first. §A.7 is that choice's mechanical consequence rather than a second decision. Option 3's
substance is taken alongside it, below.

**Re-measured before acting rather than copied from the table above, and it had grown.** The list
above measured the reference in isolation; on the tree of 2026-11-06 it flows up through
`Rendlio.Engine` into `Rendlio.Cli` and three test projects. `<PackageReference Include="PDFsharp"
/>` in `src/Rendlio.Render.Pdf` plus a solution restore takes `licence-gate check --require-nuspec`
from `clean — 132 packages across 52 projects` to **38 errors**, not seven:

| code | count | what |
|---|---|---|
| `DEP008` | 36 | the same six `Microsoft.Extensions.*` ids, once per project, in `src/Rendlio.Render.Pdf`, `src/Rendlio.Engine`, `src/Rendlio.Cli`, `tests/Rendlio.Render.Pdf.Tests`, `tests/Rendlio.Engine.Tests` and `tests/Rendlio.Cli.Tests` |
| `DEP003` | 2 | `System.Security.Cryptography.Pkcs` 8.0.1, and — new since this section was written — `System.Diagnostics.DiagnosticSource` 10.0.11, neither of which had any policy row |

`System.Diagnostics.DiagnosticSource` is the one arrival the original measurement could not have
seen: it comes in under `Microsoft.Extensions.Logging.Abstractions` on **net8.0 only**, where the
type is not in the shared framework, so it appears in the net8.0 leg of the three projects that
multi-target and in no net10.0 graph at all.

**What moved, and where the restriction is now stated** — §A.7 asks for it to be said "where the
restriction is stated, rather than letting a lock file say it", so:

1. `Microsoft.Extensions.Logging.Abstractions`, `Microsoft.Extensions.DependencyInjection` and
   `Microsoft.Extensions.Logging` left the two `apps/`-labelled `Directory.Packages.props` groups
   for a new one labelled *PdfSharp's mandatory transitives*. A `PackageVersion` is scoped to the
   file rather than to the group holding it, so this moves no resolved version and rewrote no lock
   file — verified: `git status` after the edit and a full restore names only the two edited files.
2. All six `Microsoft.Extensions.*` policy rows now name the six engine project directories above
   alongside their lane ones. They stay `projects-only`: a seventh engine project that reaches
   PdfSharp is still `DEP008`, which is the containment the ruling keeps rather than gives up.
3. `System.Security.Cryptography.Pkcs` 8.0.1 and `System.Diagnostics.DiagnosticSource` 10.0.11 have
   policy rows at `restriction: none` — the same value `PDFsharp`, `SkiaSharp` and `HarfBuzzSharp`
   carry — and pins in the same new group, because a row stays live only while it matches a pin or
   the graph (`DEP010`) and nothing referenced PdfSharp at the time. Both declare `license
   type=expression value=MIT` in their own nuspec, authors Microsoft; this table is the FS-00 §5
   record of that check, and their `evidence` fields cite it.
4. Both lane group labels stopped ending *"never referenced from `src/` or `tests/`"*. They read
   *"lane-only; the shared `Microsoft.Extensions.*` pins moved out"* now, which is what is true of
   the pins that remain, and each group's comment says which id left it and why.
5. ADR-009 §Containment and ADR-010 §Containment carry the union: four rows of ADR-009's sharing
   table and two of ADR-010's now name engine directories, and both sections say so in the same
   paragraph that promises the containment.

**The seventh arrived — 2026-11-12, RE-689's replay onto RE-684.** Item 2 above said a seventh
project reaching PdfSharp would be `DEP008`, and it was. RE-684 (FS-10 §8) added `tools/cli-spec`,
the tool that emits `cli-spec.json` from the grammar, and it references `Rendlio.Cli` for that
grammar — so through `Rendlio.Engine` it resolves the M1 emitter's closure the moment
`src/Rendlio.Render.Pdf` carries the reference. Neither branch alone could show it: RE-684's lock
file was generated on a `main` without PdfSharp, and RE-689's six lock files could not include a
project that did not exist yet. On the merged tree, measured in this order: `dotnet restore` in
locked mode (`GITHUB_ACTIONS=true` on the day; the switch is `RENDLIO_LOCKED_RESTORE=true` since
RE-1288) fails `NU1004` on `tools/cli-spec/packages.lock.json` — "the
project references rendlio.render.pdf whose dependencies has changed" — so CI's restore would have
gone red on the first push after the merge; with that one lock file regenerated (`--force-evaluate`
on the one project, LF restored by hand because NuGet writes CR LF on Windows — it gains `PDFsharp`,
`System.Security.Cryptography.Pkcs` and the six `Microsoft.Extensions.*` ids, and nothing else),
`licence-gate check --require-nuspec` reports exactly **6 × DEP008**, all six ids, all for
`tools/cli-spec`, and nothing else. Admitted by name, which is what the containment is for: the six
rows name `tools/cli-spec` beside the engine six, ADR-010 §Containment's widening table moved with
its two of them, and `licence-gate.Tests.RealRepositoryTests` — a lower bound on these rows — needed no
change. The shipped closure in the paragraph below is unchanged: `tools/cli-spec` is a build tool,
not a shipped project, but its graph is a seventh that resolves the seven ids, and the M4 review
should hear it as one more consumer of the engine's CLI rather than as a new dependency.

**The eighth arrived — 2026-11-23, RE-976.** Item 2's rule held again, and this time on a project
of the engine's own tree. RE-976 (FS-07 `PNG/pdf-raster-agreement`) gave
`tests/Rendlio.Render.Png.Tests` a `ProjectReference` on `src/Rendlio.Render.Pdf` so the pixel
diff rasterises the document `PdfSharpEmitter` actually writes rather than a re-drawn stand-in,
and PDFsharp's non-declinable stack followed the reference into that project's lock file — 72
lines of it, measured on the landing commit: the `rendlio.render.pdf` project entry the reference
itself adds, and behind it the same eight packages the seventh's regeneration brought —
`PDFsharp`, `System.Security.Cryptography.Pkcs` and the six `Microsoft.Extensions.*` members, and
nothing else. Admitted on the same terms as the seventh: the six rows name
`tests/Rendlio.Render.Png.Tests` beside the engine six and `tools/cli-spec`, they stay
`projects-only`, and a ninth project that reaches PdfSharp is still `DEP008`. One count moves with
it that the seventh's did not, and it is worth saying which: the paragraph below counts graphs of
the engine's own tree — `src/` and `tests/` — so `tools/cli-spec` has always sat outside that
count and `tests/Rendlio.Render.Png.Tests` is the seventh inside it. Read the boundary that way
rather than as "not a shipped project" above: three of the original six are test projects and none
of them ships, so shipping never was what produced six. ADR-010 §Containment's widening table
carries the directory too, as it did for the seventh, though one landing later: the policy rows
widened without it, and a census test outside `rendlio.sln` was red on `main` until the tables moved
(RE-1119). The gates that cleared the widening never executed it — which is the case for admitting
each arrival by name rather than by inspection. What did not
move is `src/Rendlio.Render.Png` itself: the PNG front's own project takes no reference on the
emitter and is named in none of these rows.

**The cost belongs in front of the M4 swap review, and this is the record of it** (option 3's
point, which composes with option 1 rather than competing with it). A PDF library that cannot be
taken without a DI-and-logging stack and a PKCS#7 implementation puts **seven ids** into the
engine's shipped dependency closure and reaches **seven graphs** of its tree for one emitter
(`tools/cli-spec` resolves the same seven ids and is not among those graphs: it is a build tool,
outside `src/` and `tests/`). That is not one of FS-07 §2's five criteria — none of them is about
the dependency graph — and it is not an argument on its own; it is a number the review should hear
alongside them, and the review is the place to decide whether an in-house emitter that needs none
of it is worth its build cost.

**What this note does not do: it does not add the `PackageReference`.** The pins, the rows and the
prose landed on their own so the emitter branch that takes the reference is a diff about an emitter.
That branch is the first real consumer proof; this one was verified by taking the reference,
restoring, and reading the gate — `dependency policy clean — 135 packages across 53 projects, 135
nuspec licences cross-checked, 14 vendored files declared, 0 errors`, with `LicenceGate.Tests`
202/202 green including `PdfSharpContainmentTests` — and then reverting it.

### A.8 Rebuilding the probe

Five files, ~700 lines, no cleverness — everything above is reproducible from this description once
§A.7 is settled. A console project with `PDFsharp`, a project reference to `Rendlio.Text`, the two
Linux native-asset packages, `IsPackable=false`, `RuntimeIdentifiers win-x64;linux-x64`, and
`InvariantGlobalization=false` (without which the culture arm passes while testing nothing, because
every culture name resolves to the invariant one).

| file | job |
|---|---|
| `SubsetSource` | drives the shipped resolver, shaper and `FontSubsetter` over the fixture's cell text; throws unless the payload matches the two pinned constants |
| `ProbeDocument` | the five cumulative variants; builds the page and the font as raw dictionaries and streams |
| `PdfBytes` | reads the saved file back as bytes — object spans, stream extraction, the uuid fixup, the `/Producer` rewrite, the xref walk |
| `Measurement` | the seven arms, printed as Markdown |
| `Program` | verbs `measure`, `digest <variant> [culture]`, `emit <variant> <path>`; `digest` applies the culture before any PdfSharp type loads, which is the only ordering under which arm 2 means anything |

Run it as `measure` on Windows and through `tools/linux-gate`'s `-Probe` verb on Ubuntu; capture
the container's stdout, which is the only record it leaves. The probe asserts nothing and returns 0
whatever it finds — the verdicts above are this document's.
