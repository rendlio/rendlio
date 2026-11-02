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

It sits inside the emitter, which is exactly where this ADR's Consequences section requires a
PdfSharp-specific workaround to live: `EndDoc()` returns `byte[]` (FS-07 §1), so the seam above the
interface never sees it.

**Cost if it were ever withdrawn.** Without it, no two runs of the engine agree and the whole of
FS-07 §8 is unreachable — so the workaround is load-bearing, not cosmetic, and the M4 re-evaluation
should weigh it as such rather than as a quirk.

### A.5 What this addendum does **not** settle

`/Producer` and the XMP packet's *content* are FS-07 §9 and §7 rows 1–2 — criterion **1**'s
territory, whose instrument is veraPDF and whose owner is the PDF/A child. Nothing here is a
criterion-1 verdict. What the evidence does is narrow what that child faces:

- the packet PdfSharp writes carries **no `pdfaid`**, so PDF/A-2b identification is absent from the
  document the catalog points at, and writing a second packet does not fix it;
- `/Producer` disagrees with FS-07 §9 in every variant;
- both are reachable by the same length-preserving post-save technique (arms 6 and 7), but the XMP
  case is harder than the Producer case: the replacement packet must fit the room PdfSharp's packet
  left, and that room varies with the DocInfo fields, so it needs a bound before it can be relied
  on. **That bound has not been measured.**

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
9. **Settle §A.7 before you write the `PackageReference`.** As the tree stands, adding PdfSharp to
   any project reds a gate, and the emitter cannot land a green branch until that is resolved. It is
   the first thing to do, not the last.

### A.7 PdfSharp cannot be referenced from anywhere in this repository yet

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
