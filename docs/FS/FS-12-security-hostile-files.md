# FS-12 — Security & Hostile Files

**Purpose.** Rendlio Sheets runs on users' machines against workbooks it must assume are hostile. This module defines the threat model, the guarded container/XML pipeline, the canonical resource-limit registry with `RENDLIO_MAX_*` overrides, limit-hit and cancellation semantics, the fuzzing programme, static code-safety enforcement, supply-chain controls, and the playground sandbox flag.

## Scope

| Milestone | In scope | Out of scope |
|---|---|---|
| M1 | Guarded ZIP/OPC walker; hardened XML parsing; full limits registry and `ResourceGovernor`; timeout, memory soft cap, cancellation; no-partial-output protocol; analyzer rules; sandbox flag implementation; fuzz targets for zip walker, XML part parsers, number-format parser | — |
| M1S | Image pre-decode guarding (pixel cap, per-sheet count) — lands with raster images; chart-parser fuzz target — lands with charts | — |
| M4 | Formula structural caps active in strict-v1 (defined in FS-11 §3.2); hyperlink scheme allowlist (with hyperlinks GA) | — |
| M5 | Performance-tuned defaults re-validated against the 500-page/1 GB target | — |
| OUT (permanent) | Macro/VBA execution (never executed, only detected by FS-01); external data refresh; any network access from the engine; decrypting encrypted workbooks | — |

## 1. Trust model and principles

1. **The input file is hostile.** Every byte of the `.xlsx`/`.xlsm` container is attacker-controlled: ZIP structures, XML, strings, styles, images, chart parts, formulas.
2. **Fonts are trusted, by construction.** Rendlio never reads font data from the input file. The only fonts parsed (by HarfBuzzSharp/SkiaSharp) are (a) the bundled fonts shipped with Rendlio and (b) fonts from the user-configured fonts directory — the user's own trust domain: they choose what they place there, exactly as they choose what they install system-wide. The sandbox build removes (b) and system fonts entirely (§16).
3. **No dynamic behaviour.** The engine contains no dynamic code loading, no reflection over input-derived data, no process spawning, and no network I/O. Enforced by analyzer RENDLIO001 (§13).
4. **Fail closed, fail honestly.** Any limit or structural rejection produces a defined exit code, a compat report naming the cause, and never a truncated output document.
5. **Determinism is preserved.** Governor checkpoints and limits introduce no output variance; there is no randomness anywhere in the engine (temp-file naming included, §10).

## 2. Threat model

| # | Threat | Vector | Impact if unmitigated | Mitigation | Verified by |
|---|---|---|---|---|---|
| T1 | Zip-slip / path traversal | OPC part names containing `..`, absolute paths, drive letters, backslashes | Writes outside target dir; part-name confusion | Never extract to disk; part-name validation (§3.2); reject, exit 3 | SEC-zip-slip; fuzz-zip |
| T2 | Decompression bomb | Entries with extreme compression ratios | Memory/CPU exhaustion | Streaming decompression with per-entry ratio cap (1000:1 past a 1 MiB floor) and total-uncompressed cap | SEC-ratio-bomb |
| T3 | Malicious ZIP structure | Overlapping entries, forged central directory, duplicate names, multi-disk/encrypted flags | Parser confusion, differential attacks | Central-directory-driven single walk; local/central cross-check; duplicates and unsupported features rejected, exit 3 | SEC-duplicate-part; fuzz-zip |
| T4 | XXE | `DOCTYPE` with external entities in any XML part | Local file disclosure; SSRF | `DtdProcessing.Prohibit`; `XmlResolver = null`; any DOCTYPE rejects the file, exit 3 | SEC-xxe |
| T5 | Billion laughs | Recursive entity expansion | CPU/memory exhaustion | Same DTD prohibition (no entities ever expanded) | SEC-billion-laughs |
| T6 | Deep XML nesting | Thousands of nested elements | Stack overflow / crash | Guarded reader depth counter, cap 128, exit 4 | SEC-deep-xml; fuzz-xml-* |
| T7 | sharedStrings/styles explosion | Millions of `si`/`xf` entries | Memory exhaustion | Entry-count caps (2M strings, 65,490 styles), streaming parse, exit 4 | SEC-sharedstrings-explosion; SEC-styles-overflow |
| T8 | Merged-range explosion | 100k+ `mergeCell` entries | Quadratic layout CPU | Cap 100k, exit 4; interval-indexed merge lookup in Rendlio.Layout | SEC-merge-explosion |
| T9 | Huge used range | Dimension spoofing; 1M-row sheets | CPU/memory exhaustion | Used-range cell cap 50M with graceful exit 4; row-loop governor checkpoints | SEC-cells-cap; SEC-timeout-1m-rows |
| T10 | Formula bomb | 8 KB deeply nested formulas fed to the strict-v1 parser | Parser stack/CPU blowup | Off mode never parses formula text; strict-v1 caps: length 8,192, depth 64, args 255 (FS-11 §3.2), closure cap 10M cells | REC-strict fixtures; engine-side fuzzing (§14.3) |
| T11 | Image decompression bomb | 100,000×100,000-pixel PNG/JPEG | Memory exhaustion during decode | Header-only bounds query before decode; 100 MP per-image cap; 1,000 images/sheet cap | SEC-image-100mp |
| T12 | Font parsing attack | Malicious font file | Memory corruption in font stack | Fonts never read from input (§1.2); sandbox restricts to bundled fonts only | Code review; analyzer-audited font loading paths |
| T13 | Memory exhaustion (general) | Any combination of the above | Host DoS | Memory soft cap with GC-monitored checkpoints (§7) | SEC memory tests |
| T14 | CPU exhaustion (general) | Any combination | Host DoS | Wall-clock timeout + watchdog (§8); cooperative cancellation (§9) | SEC-timeout-1m-rows |
| T15 | Encrypted / CFB container | File begins with CFB magic `D0 CF 11 E0` (encrypted OOXML or legacy `.xls`) | Parser confusion | Magic sniffing before ZIP walk; reject, exit 3 | SEC-encrypted-cfb |
| T16 | Malicious hyperlink schemes (M4) | `javascript:`/`file:` link targets, PDF Launch actions | Code execution on PDF click | PDF emitter writes URI actions only, scheme allowlist `http`, `https`, `mailto`; never `/Launch` | Hyperlink fixtures (FS-07 companion) |
| T17 | Page-count explosion | An explicit `_xlnm.Print_Area` over the whole addressable sheet (`$A$1:$XFD$1048576`) on an otherwise empty worksheet — FS-03 §4.1 prints explicit areas untrimmed, "pages may be blank" | Tens of millions of IR pages allocated in layout before any emitter runs (hundreds of millions at 400 %); memory exhaustion the timeout does not reach in time | Workbook page-count cap (`RENDLIO_MAX_PAGES`, default 10,000), charged per print area before its pages are materialised, exit 4 | SEC-page-explosion |
| T18 | Grid explosion | A sheet-scoped `_xlnm.Print_Area` that is a union of ~2,500 full-height areas (`Sheet1!$A:$A,Sheet1!$A:$A,…` — as many as the 32,767-character string cap admits) on a worksheet whose two cells are the first and last of column A and whose `sheetFormatPr` states `zeroHeight="1"`. FS-03 §4.1 paginates each member separately, and meets the axis the reference left unstated with FS-01 §3's used range — which those two cells make the whole column, so nothing is clipped — while §3.1 makes every row the file does not state a zero-height row, so each member is one page (§6.3 never closes a band) and 1,048,576 row records | ~2.6 × 10⁹ `RowMetric` records — on the order of 100 GB, all retained for one sheet — and as many report calls, asked of a few-kilobyte file under every other row of §5: the page cap sees ~2,500 pages, the cell cap two cells, and the timeout reaches it only as §8's backstop | Workbook grid-entry cap (`RENDLIO_MAX_GRID_ENTRIES`, default 10,000,000), charged per sheet with the rows and columns of every area's grid before the first of them is built, exit 4 | SEC-grid-explosion |

Macros/VBA (`vbaProject.bin`) are never executed or parsed beyond presence detection (FS-01 reports the part; execution is permanently OUT).

## 3. Guarded container walk (Rendlio.Ooxml)

### 3.1 Walk algorithm

1. Check file size against `RENDLIO_MAX_FILE_SIZE` before opening (W8001, exit 4).
2. Sniff magic bytes: `50 4B 03 04` / `50 4B 05 06` required. File-identity failures belong to FS-01 §1.1: `D0 CF 11 E0` (CFB: encrypted workbook or legacy `.xls`) → FS-01 **W1002**, exit 3, with FS-01's refined message; anything else → FS-01 **W1001** (not a workbook), exit 3.
3. Read the end-of-central-directory record and central directory once. Entry count > `RENDLIO_MAX_ZIP_ENTRIES` → W8002, exit 4. Multi-disk archives, encrypted entries, or compression methods other than Stored/Deflate → W8008, exit 3. ZIP64 is accepted within all caps.
4. Validate every part name (§3.2). Duplicate names after validation → W8006, exit 3.
5. For each part, on demand, stream-decompress with two live counters: `bytesOut` per entry and `totalOut` across entries. Abort when `bytesOut > RENDLIO_MAX_ENTRY_UNCOMPRESSED` (W8013, exit 4), when `totalOut > RENDLIO_MAX_UNCOMPRESSED_TOTAL` (W8003, exit 4), or when `bytesOut > 1 MiB` (1,048,576 B) and `bytesOut / bytesIn > RENDLIO_MAX_COMPRESSION_RATIO` (W8004, exit 4). The floor keeps tiny, highly compressible parts out of the ratio guard entirely; the comparison is integer division, so the guard fires at 1001:1 and not at 1000.4:1. When the stream ends, `bytesOut` **must equal** the uncompressed size the central directory declares for the entry; any other value → **W8014, exit 3**. Equality, not a ceiling: the declared size is what the per-entry cap above is pre-checked against, so an entry declaring little and producing much would otherwise slip past that pre-check, and an entry producing less is a truncated payload that no decoder reports as an error. **Ordering (normative):** the three live counters are evaluated as the entry inflates and the length comparison only once its stream has ended, so a counter breach is always reported ahead of a length mismatch in the same entry — an entry that both lies about its size and carries the run past a cap is refused as W8013/W8003/W8004, never as W8014, and `SEC/total-bomb` depends on exactly that precedence.
6. Cross-check each entry's local header against its central-directory record (signature, name bytes, general-purpose flags, method, CRC, sizes); mismatch → W8007, exit 3. Data is always read via central-directory offsets, never by scanning local headers, so overlapping-entry tricks resolve deterministically or fail. **Data descriptors:** when general-purpose bit 3 is set, APPNOTE 4.3.9/4.4.4 *requires* the local header's CRC and both sizes to be zero and repeats them after the data — every streaming ZIP producer writes this. Comparing those three fields to the central values would therefore reject a large share of legitimate workbooks; the cross-check instead requires them to be zero (i.e. that the local header asserts nothing), and compares the remaining fields as above. ZIP64 local headers store `0xFFFFFFFF` placeholders and their true sizes in the entry's own ZIP64 extra field, which is where the comparison reads them from.
7. Parts are decompressed to memory streams only. Rendlio never extracts input content to the file system.

**"On demand" means reachable (normative).** Step 5's *on demand* is the whole of the rule, not a
performance note. The set a run inflates is exactly two things and nothing else:

1. **The entries the package format fixes by name** — `[Content_Types].xml`, `_rels/.rels`, and each
   part's derived `<dir>/_rels/<file>.rels` (ECMA-376 Part 2 §9.3, §10.2). These are opened by name
   because they *cannot* be reached any other way: a relationship part is never the target of a
   relationship. They pass through step 5's counters like any other part, so a bomb named
   `xl/_rels/workbook.xml.rels` is refused as W8004 exactly as one named `xl/sharedStrings.xml` is.
2. **Everything FS-01 §2's part graph reaches from there by following relationships.** No other
   part is ever located by name — §2 states that the conventional names are illustrative, so a
   producer may put any role anywhere.

A ZIP entry outside both — one that is not a format-fixed name and that no relationship points at —
is therefore **never decompressed, never counted against any of step 5's three counters, never
handed to the guarded XML reader, and never reported**: not as a warning, not as an unsupported
feature, not at all. The division is exactly steps 3–4 against steps 5–6: the entry count, every
part name and the duplicate check are evaluated eagerly over the whole central directory and so
cover an unreachable entry, while the local-header cross-check of step 6 and the three counters of
step 5 run when the part is opened and so do not. The same holds for a part the graph *records*
but does not read (FS-01 §2.1 `Recorded`, §2.2 `Detected`): drawings, charts, media and the
detect-only parts contribute nothing to `totalOut` at M1.

This is the correct disposition rather than a gap, and it follows from what the counters are for.
Threats T2, T5, T6 and T7 are all "a part Rendlio reads costs more to read than the run can
afford"; an entry Rendlio does not read costs nothing, so there is nothing for a limit to bound.
Reporting one would be worse than silent: it would mean walking — and therefore inflating —
every entry in order to describe archive content the conversion never depended on, which is
precisely the work step 5 exists to avoid. An operator's counterpart to this rule is that the
report describes the *conversion*, not the archive.

The consequence for this module's own fixtures is that a hostile payload has to be declared as
well as carried, or the file is not hostile to Rendlio at all. `SEC/ratio-bomb`,
`SEC/billion-laughs` and `SEC/entry-bomb` each declare their shared-string part with a
`[Content_Types].xml` override and a workbook relationship for exactly this reason; before
RE-194 they carried it undeclared and the assembled pipeline converted all three successfully at
exit 0 while a read-every-part test rig reported the refusals their fixture rows promise.
`SEC/total-bomb` is the one row this rule leaves unreachable at M1 — see the §Fixtures note and
**OPEN-15**.

**Calibration of the ratio guard (normative; resolves OPEN-2, opens OPEN-12).** The floor and the cap were measured, not chosen. Evidence: `docs/internal/discovery/OPEN-2-ratio-floor.md`; rig: `tests/Rendlio.Ooxml.Tests/CompressionRatioProbe.cs`, replayed on every build by `CompressionRatioFloorTests`.

1. **The floor is 1 MiB and stays there.** Across 704 real workbooks (14,640 parts) only six parts produce more than 1 MiB, and the worst running ratio any of them shows is **22:1** — a 45× margin under the cap. The floor's job is to keep the other 14,634 parts out of the guard: `printerSettings*.bin`, `.rels` and small XML routinely reach 24:1 at a few kilobytes, and 287 of them pass a 64 KiB floor. Raising the floor further buys nothing measurable and is bounded above by the SEC-ratio-bomb fixture, whose bomb part is 4 MiB — a floor at 4 MiB never samples it and W8004 stops firing.
2. **The floor is not the knob that governs false positives.** The worst ratio a part can show past a floor is non-increasing in the floor, but for a *uniform* part it is flat: the measurement's `sharedstrings-empty-items` case shows 507:1 at a 64 KiB floor and 506:1 at 4 MiB. A part that is compressible all the way through is equally compressible whichever prefix the guard samples, so no floor value can protect it. Only the cap can.
3. **The cap is 1000:1 because the format's own ceiling is 1032:1.** DEFLATE cannot amplify further than 1032:1 (RFC 1951: 258 bytes is the longest match a single length/distance pair encodes). The measurement constructed the most compressible parts ECMA-376 permits and found five shapes legal SpreadsheetML reaches past 1 MiB — 252:1, 257:1, 405:1, 507:1 and **786:1** — every one of which the previous 200:1 default would have refused, and none of which is hostile. Both the guard and the probe compare with a strict `>` on the *integer* ratio, so the window follows from two inequalities rather than from the real-valued measurements: SEC-ratio-bomb must fire, and its integer running ratio is 1027, so `1027 > cap` and therefore `cap <= 1026`; the worst legitimate part must not fire, and its integer ratio is 786, so `NOT (786 > cap)` and therefore `cap >= 786`. The false-positive-free window is **[786, 1026]** — note that 1027 is *outside* it (at `cap = 1027` the bomb escapes) and 786 is *inside* it. 1000:1 sits near the upper end, because the two failure modes are not symmetric — a cap set too low refuses a user's workbook, which ships silently, while a cap set too high fails the fixture, which is a loud test failure, and the fixture's 1027:1 is fixed by the format's arithmetic rather than by an implementation choice.
4. **W8004 is an early exit, not a load-bearing control.** A cap this close to the ceiling is trivially evaded: an attacker who compresses at 990:1 instead of 1027:1 passes the guard and loses 3.6% of their amplification. What actually bounds a decompression bomb is the absolute triple — `RENDLIO_MAX_FILE_SIZE` (500 MB in), `RENDLIO_MAX_ENTRY_UNCOMPRESSED` (512 MiB per part) and `RENDLIO_MAX_UNCOMPRESSED_TOTAL` (2 GB per run). W8004's value is that it refuses the canonical constant-run bomb after ~1 MiB instead of after 512 MiB. **OPEN-12** carries the question of whether a control with that profile should keep an exit-4 refusal.
5. **The margin holds across two deflate implementations.** The residual risk in item 3 is that a runtime's encoder gets worse and the bomb stops clearing the cap. `Rendlio.Ooxml.Tests` multi-targets net8.0 and net10.0, whose runtimes do not ship the same deflate: the runtime-compressed dense cases differ by up to 3% between them (`worksheet-dense-numeric` is 5.99:1 on net8.0 and 5.81:1 on net10.0). Every ratio the decision rests on is nonetheless *identical* on both — the five over-200:1 shapes including the 786:1 worst case, and the bomb's 1027:1, which is read from committed bytes and so depends only on the decompressor. A constant run is where every competent encoder converges, which is what makes the thin margin safe.

**Undecodable entry data (normative; OPEN-7, resolved 2026-10-04).** An entry can satisfy every rule above — a supported method, a local header that agrees with its central record, sizes inside every cap — and still fail to decompress, because the compressed bytes are not a valid deflate stream. That outcome is **W8014, exit 3**, naming the entry. It is refused rather than tolerated for the reason every rejection here is: the alternative, letting the decompressor's own exception escape, would breach §1.4.

W8014 exists as its own row instead of the W8008 it used to share because the two carry different instructions to an operator, and because the case is common enough for that to matter. Measured over the whole-file corruption sweeps recorded in an internal design note: a single damaged byte anywhere in a committed workbook produced an undecodable deflate stream in **20–26%** of variants, against **5–6%** for the genuinely unsupported ZIP features W8008 names — the "damaged" case was the more frequent of the two by roughly 3.6:1. That ratio is what decided the split, and it was measured before step 5 gained its length clause; with the clause, W8014 answers **34.8–51.7%** of the same sweep against W8008's unchanged **5.5–5.8%**, so the case for giving it its own row only got stronger. Reporting both under one code left the operator with a message ending "(encryption, multi-disk, or compression method)" for a file whose actual remedy is to fetch an intact copy; nothing in the report distinguished them, so the split is what makes W8008's own parenthetical true. Both remain exit 3: damage is not a tunable quantity (§5).

The same sweeps measure what the walk still does *not* catch, and step 5's length clause moved that number a long way. Before it, 40–46% of single-byte damage in that workbook — and 96–97% of damage confined to a deflate stream — inflated into silently different content. With it, what survives is only damage that lands on the declared length exactly: **14.2–31.1%** whole-file and **13.6–49.4%** deflate-only, and for a 512-byte burst inside a deflate stream, **none at all** (99.3% W8014). What remains uncaught is therefore a content question and no longer a length one: step 6 compares the CRC *fields* of the two headers to each other, and no step verifies the CRC of the produced bytes. Whether Rendlio should verify it, and whether that rule belongs here or to FS-01's parse-fidelity codes, is **OPEN-14** — narrowed by this clause, not answered by it.

**Implementation note (normative).** The walk owns its central-directory reader; it does not layer a second ZIP parser over the same bytes. Two parsers reading one archive is the differential-attack surface T3 names, and `System.IO.Compression.ZipArchive` in particular exposes neither the local-header fields step 6 needs nor the consumed-input count step 5's ratio guard divides by. Decompression itself uses `System.IO.Compression.DeflateStream` (Deflate) or a direct copy (Stored) over the byte range the central directory points at, with the counters wrapped around the input side. This supersedes FS-01 §1.2 item 1's earlier `ZipArchive`-plus-raw-scan sketch.

### 3.2 OPC part-name validation

Reject (W8005, exit 3) any entry name that:

1. is not valid UTF-8 (when general-purpose flag bit 11 is set) or not valid CP437 otherwise, or contains code points below U+0020 or the DEL character;
2. contains a backslash, begins with `/`, contains an empty segment (`//`), or has any segment equal to `.` or `..`;
3. matches a drive-letter prefix (`^[A-Za-z]:`), or whose percent-decoded form violates rule 2 (`%2e`, `%2f`, `%5c` traversal encodings);
4. exceeds 1,024 characters.

Part-name comparison (for duplicates and lookups) is ASCII case-insensitive, matching OPC part-name equivalence.

**ZIP directory entries.** An empty entry whose name ends in `/` is a ZIP directory marker, not an OPC part. Rule 2's empty-segment clause is spelled `(//)` and is not aimed at a trailing slash; producers that emit directory markers are common and their workbooks are not hostile. The walk therefore drops such entries before validation — they contribute no part, take part in no duplicate check, and are never opened. The part-name validator itself stays strict: `xl/` presented as a part name is a rule-2 rejection.

## 4. Hardened XML parsing

All XML parts are read through a single factory, `GuardedXml.CreateReader(Stream, ResourceGovernor, string partName)` — direct `XmlReader.Create` calls elsewhere are an analyzer error (RENDLIO005, §13). The part name is an argument because every warning the factory can raise (W8009, W8010, W8102) names the part in its message template. The factory enforces:

1. `DtdProcessing = DtdProcessing.Prohibit` and `XmlResolver = null`; any `DOCTYPE` therefore rejects the part → W8009, exit 3 (covers XXE and billion-laughs categorically). **Classification (normative).** `Prohibit` raises an ordinary `XmlException`, indistinguishable on the public surface from a syntax error — yet W8009 and FS-01's W1004 are different report entries. The guard therefore classifies on the error path only: when the reader throws, the part's prolog is scanned (UTF-8 with or without BOM, UTF-16 with BOM — the encodings FS-01 §1.4 admits) for a `DOCTYPE` ahead of the root element, skipping the XML declaration, processing instructions and comments. Found → W8009; not found → the `XmlException` stands and FS-01 reports it. The scan costs nothing on the success path and never depends on a localised exception message.
2. A wrapping depth counter: element depth > `RENDLIO_MAX_XML_DEPTH` → W8010, exit 4 (`XmlReaderSettings` has no depth limit of its own, so the guard counts `ReadStartElement`/`EndElement` pairs).
3. String-length enforcement while reading text nodes: any single cell string, shared-string item, or attribute value longer than `RENDLIO_MAX_STRING_LENGTH` → W8102, exit 4.
4. Governor checkpoints every 10,000 nodes.

All SpreadsheetML parts are parsed streaming (`XmlReader`, never `XDocument`/DOM) so peak memory tracks the model, not the raw XML.

## 5. Resource limits — canonical registry

This table is the single source of truth for every quantitative limit in Rendlio. Precedence: CLI flag > environment variable > default. An unparseable override value is a usage error, exit 3.

**What "parseable" means (normative).** An override is parseable when it is a base-10 integer of ASCII digits only — no sign, no separators, no whitespace, no radix prefix, no fractional part — read in the invariant culture, strictly greater than zero, and within the range of the row's type (`RENDLIO_TIMEOUT` is whole seconds). A variable that is unset **or set to the empty string** is not an override: clearing a variable is how a host removes one, and on Windows the two states are indistinguishable. Everything else is the usage error above: values are never clamped, rounded, or partially honoured, because a limit silently weaker than the operator asked for is worse than a refusal.

| Limit | Env override | CLI flag | Default | On breach |
|---|---|---|---|---|
| Input file size | `RENDLIO_MAX_FILE_SIZE` | — | 500 MB (524,288,000 B) | W8001, exit 4 |
| ZIP entry count | `RENDLIO_MAX_ZIP_ENTRIES` | — | 10,000 | W8002, exit 4 |
| Total uncompressed bytes | `RENDLIO_MAX_UNCOMPRESSED_TOTAL` | — | 2 GB (2,147,483,648 B) | W8003, exit 4 |
| Per-entry uncompressed bytes | `RENDLIO_MAX_ENTRY_UNCOMPRESSED` | — | 512 MiB (536,870,912 B) | W8013, exit 4 |
| Per-entry compression ratio | `RENDLIO_MAX_COMPRESSION_RATIO` | — | 1000:1 (past a 1 MiB floor; §3.1) | W8004, exit 4 |
| XML element depth | `RENDLIO_MAX_XML_DEPTH` | — | 128 | W8010, exit 4 |
| Shared-string entries | `RENDLIO_MAX_SHARED_STRINGS` | — | 2,000,000 | W8101, exit 4 |
| Single string length | `RENDLIO_MAX_STRING_LENGTH` | — | 32,767 chars (the file format's own cell-text cap) | W8102, exit 4 |
| Style records (`cellXfs` entries) | `RENDLIO_MAX_STYLES` | — | 65,490 (the format's own cap) | W8103, exit 4 |
| Merged ranges | `RENDLIO_MAX_MERGED_RANGES` | — | 100,000 | W8104, exit 4 |
| Images per sheet | `RENDLIO_MAX_IMAGES_PER_SHEET` | — | 1,000 | W8105, exit 4 |
| Pixels per image decode | `RENDLIO_MAX_IMAGE_PIXELS` | — | 100,000,000 (100 MP) | W8106 warn; image skipped; exit ≥ 1 (§11) |
| Sheet count | `RENDLIO_MAX_SHEETS` | — | 1,000 | W8107, exit 4 |
| Used-range cells (workbook total) | `RENDLIO_MAX_CELLS` | — | 50,000,000 | W8108, graceful exit 4 |
| Pages (workbook total) | `RENDLIO_MAX_PAGES` | — | 10,000 | W8113, exit 4 — charged per print area before its pages are materialised; enforced in `Rendlio.Layout` (FS-03 §6.3) |
| Grid entries (workbook total) | `RENDLIO_MAX_GRID_ENTRIES` | — | 10,000,000 | W8114, exit 4 — one per row and one per column of every print area's grid, title bands included; charged per sheet before the first of its grids is built; enforced in `Rendlio.Layout` (FS-03 §6.3) |
| Wall-clock timeout | `RENDLIO_TIMEOUT` (seconds) | `--timeout` | 300 s CLI; 60 s under `RENDLIO_SANDBOX=1` | W8109, exit 4 |
| Memory soft cap | `RENDLIO_MAX_MEMORY` (bytes) | `--max-memory` (MB) | unset (no cap); sandbox/playground sets it (§16). FS-10 §2 prints a `1024` MB CLI default instead — **FS-10 OPEN-3**; this column is what the engine applies | W8110, exit 4 |
| CF rules per sheet (FS-04) | `RENDLIO_MAX_CF_RULES` | — | 65,536 | W2512 error; remaining rules skipped; conversion continues (defined in FS-04 §8) |
| Cells in one CF rule's statistics domain (FS-04) | `RENDLIO_MAX_CF_STATS_CELLS` | — | 4,000,000 | W2512 error; remaining rules skipped; conversion continues (defined in FS-04 §8) |
| CF (rule × cell) evaluations per sheet (FS-04) | `RENDLIO_MAX_CF_EVALUATIONS` | — | 10,000,000 | W2512 error; remaining rules skipped; conversion continues (defined in FS-04 §8) |
| Recalc closure cells (FS-11) | `RENDLIO_MAX_RECALC_CELLS` | — | 10,000,000 | W6108, exit 4 (defined in FS-11) |
| Formula length / depth / args (FS-11, strict-v1 only) | — | — | 8,192 chars / 64 / 255 | W6109, exit 3 (defined in FS-11) |
| Number-format code length (FS-02) | — (deliberate, see below) | — | 255 UTF-16 units | W2109 warn; the code is rejected and `General` renders in its place; conversion continues; exit ≥ 1 (FS-10 §4) (defined in FS-02 §4) |
| Compiled-format cache entries (FS-02) | — (deliberate, see below) | — | 10,000 | none — silent LRU eviction; output and report are unchanged (defined in FS-02 §5) |

```csharp
public sealed record ResourceLimits(
    long MaxFileSizeBytes, int MaxZipEntries, long MaxUncompressedTotal,
    long MaxEntryUncompressed,
    int MaxCompressionRatio, int MaxXmlDepth, int MaxSharedStrings,
    int MaxStringLength, int MaxStyles, int MaxMergedRanges,
    int MaxImagesPerSheet, long MaxImagePixels, int MaxSheets,
    long MaxUsedRangeCells, int MaxPages, long MaxGridEntries, TimeSpan Timeout, long? MaxMemoryBytes,
    int MaxCfRulesPerSheet, long MaxCfStatsDomainCells, long MaxCfEvaluations);
```

**The three FS-04 rows: registered here, resolved here, enforced there.** Unlike FS-11's and FS-02's, they *are* fields of `ResourceLimits` — because they take overrides, and this table's precedence (flag > environment > default) has exactly one implementation. They are **not** enforced by `ResourceGovernor` (§6): FS-04 §8 spends them in the conditional-formatting front, which takes the resolved record. Their breach is the one graceful class in this table besides `RENDLIO_MAX_IMAGE_PIXELS` — the remaining rules of the sheet are skipped, the affected features are reported and the conversion **continues**, so none of them maps to exit 4.

**The page-count row: registered here, resolved here, enforced in `Rendlio.Layout`.** Like the FS-04 rows it *is* a field of `ResourceLimits` and is **not** enforced by `ResourceGovernor` (§6): FS-03 §6.3 spends it in the pagination pass, charging each print area's `strips × bands` against a workbook-total budget the moment both axes are cut and *before* the area's pages are materialised, so a breaching area allocates nothing beyond its grid and its two axis passes — T17's full-sheet print area is linear in the area's extent, not in the product. Unlike the FS-04 rows its breach is **not** graceful — W8113, `resource-limit`, exit 4, the class every other W8xxx row in this table is in — because there is no partial rendering to fall back to: a document whose page count had been clamped would be a silently truncated document, which is exactly what §10 forbids. The number W8113 quotes is the total the pagination reached including the breaching area, a lower bound on what the workbook would have printed. The 10,000 default is twenty times URS-NFR-01's 500-page target and a first cut rather than a measurement — **OPEN-16**.

**The grid-entry row: the page-count row's sibling, charged one step earlier.** The page cap bounds `strips × bands`; it does not bound the cost of building an area's grid, which is one `RowMetric` per row and one `ColMetric` per column of the area (FS-03 §2, §3, §13) however few pages the area cuts to. FS-03 §3.1's `zeroHeight` makes that gap exploitable: every row the file does not state is a zero-height row, so a full-height area over a sheet that spans it is one page and 1,048,576 records, and a `_xlnm.Print_Area` union repeats it once per member — T18. §4.1's whole-axis clip (FS-03 **OPEN-48**) bounds the vector to sheets whose used range really is that tall, which is the honest bound rather than a smaller one: a whole-column area on a forty-row sheet is now forty rows of grid, and a whole-column area on a sheet a million rows deep is still a million. `RENDLIO_MAX_GRID_ENTRIES` is therefore charged where the page cap cannot be: every area's grid range is known once FS-03 §4 has decided a sheet's rectangles and §6.1 its titles, so `Rendlio.Layout` charges the **whole sheet's sum** against a workbook-total budget *before the sheet's first grid is built*, and a breaching sheet allocates nothing at all — T18's workbook is refused as one number computed from 2,500 rectangles. Per sheet rather than per area because the retention that makes this a memory bound is per sheet (every area's grid of one sheet is held until that sheet's pages are built), and because a per-area charge would build nine full-height grids before refusing the tenth; per sheet rather than per workbook because §4 and §6.1 are resolved inside each sheet's own pass, in sheet order, with their report entries written at the moment of decision. Like the page row it is a field of `ResourceLimits`, not enforced by `ResourceGovernor` (§6), and **not** graceful — W8114, `resource-limit`, exit 4 — for the same reason. The number W8114 quotes is the running total including the breaching sheet, a lower bound on what the workbook would have materialised. The 10,000,000 default is ten times what one full-height area costs and a fifth of `RENDLIO_MAX_CELLS` — a used-range sheet's grid is its rows plus its columns, never more than its cells plus one, so a workbook that reaches this cap by trimming alone is already carrying ten million cells — and is a first cut rather than a measurement — **OPEN-17**.

**The two FS-02 rows: registered here, enforced there, and deliberately not tunable.** They are in this table because it is the single source of truth for every quantitative limit, and an operator looking up "what caps a format code" must find it in one place. They are *not* fields of `ResourceLimits` and not enforced by `ResourceGovernor` (§6): they carry no override, so there is nothing for the governor to plumb, and `Rendlio.NumberFormats` is a leaf library that cannot reference the governor. This is the shape the FS-11 rows above already use — registered centrally, defined and enforced by the owning module.

Neither row takes a `RENDLIO_MAX_*` override, and that is a ruling rather than an omission:

- **255 UTF-16 units is output-affecting.** Raise it on one machine and a 300-unit format code renders as the author wrote it; leave it on another and the same cell renders `General`. That is the same input producing different pixels per environment, which FS-00 §3 R4 forbids. Overrides in the table above are almost all conversion-refusing — a breach is exit 4, so exposing the knob cannot make one workbook render two ways. There are exactly four exceptions, and this ruling names them rather than quantifying over the table: `RENDLIO_MAX_IMAGE_PIXELS` warns and continues (W8106, an `F-SEC-image-guard` occurrence with status `skipped`, exit ≥ 1 — §11), and FS-04 §8's three CF caps — `RENDLIO_MAX_CF_RULES`, `RENDLIO_MAX_CF_STATS_CELLS` and `RENDLIO_MAX_CF_EVALUATIONS` — skip the sheet's remaining rules and continue (W2512, `F-CF-*` occurrences with status `skipped`). All four therefore change what is drawn. None is a precedent for the 255-unit cap, on the ground this document already records for the image row and FS-04 §8 records for its three: the cost each of them bounds is **unbounded in the input** — an image's decode cost until its header is read (T11), and a sheet's CF work as the product of its rule count and its cell count — so *some* cap has to sit in front of it and no value of that cap is the faithful one. An operator with a legitimately large workbook and a machine to run it on is the only party who can say what the right value is, which is what the override is for; and the deviation is never silent, because the skip is a reported occurrence. Whether the image breach should skip or abort is itself unsettled — **OPEN-3**. Neither ground holds for the 255-unit cap. Both settings of it complete, and each yields a different faithful-*looking* rendering of the same cell, so an override would be choosing between the two per machine.
- **10,000 cache entries is output-neutral only because eviction re-reports nothing** (FS-02 §5's caching-vs-diagnostics rule: the caller owns the already-reported set, so an evict-and-recompile cycle produces a byte-identical report). An override would therefore buy no observable behaviour at all, while adding a knob an attacker-supplied environment could use to raise the engine's memory ceiling. A pure-memory knob with no observable benefit is not worth its hostile surface.

Both are one-way ratchets: adding an override later is additive and breaks no consumer, so declining one now costs nothing that cannot be recovered. Wiring one would need a Feature WI for the CLI/env plumbing — it is not a documentation change.

Benign, recoverable parse malformations use the W1xxx range and are defined in FS-01. FS-12 owns every rejection whose purpose is defence: quantitative `RENDLIO_MAX_*` breaches map to exit 4 (resource limit) **except the four graceful rows named above**, whose breach skips the affected content and lets the conversion finish; structural hostility that is not a tunable quantity (traversal, DTD, duplicate parts, header mismatch, unsupported zip features, encrypted/unknown containers, sandbox-disabled options) maps to exit 3 (invalid input).

## 6. Enforcement — `ResourceGovernor`

```csharp
public sealed class ResourceGovernor
{
    public ResourceGovernor(ResourceLimits limits, CancellationToken hostToken);
    public CancellationToken Token { get; }          // linked: host + watchdog
    public void Checkpoint(PipelineStage stage);     // throws OperationCanceledException
                                                     // or ResourceLimitException(LimitKind)
    public void AddTrackedNativeBytes(long bytes);   // image decodes register expected buffers
}
public enum PipelineStage { Parse, Model, Recalc, Layout, Render, Report }
```

A single governor instance flows through all pipeline stages. **Checkpoint cadence (normative):**

1. on entry and exit of every pipeline stage;
2. every 1,000 rows inside worksheet parsing and inside layout row processing;
3. every 10,000 entries inside sharedStrings/styles parsing and every 10,000 XML nodes in the guarded reader;
4. per IR page during rendering; per image decode; per engine batch during strict-v1 evaluation.

Each `Checkpoint` call performs, in order: (a) throw if the **host's** token was cancelled; (b) elapsed wall clock vs timeout; (c) memory check per §7. A thrown `ResourceLimitException` unwinds to the single top-level handler, which runs the no-partial-output protocol (§10) and exits 4.

Step (a) reads the host's token, not the linked `Token`: the watchdog of §8 item 3 cancels the linked source at the deadline, so checking the linked token first would report every timeout as W8111 (cancelled) instead of W8109 (timed out), contradicting §8 item 2. Downstream code still observes the linked `Token` — it only needs to stop, not to name the reason.

**Implementation (normative).** The cadence is a primitive, not a habit each stage is trusted to keep — the same argument §10 makes for its write protocol. Item 1 is `ResourceGovernor.RunStage(PipelineStage, …)`, which brackets a stage body with its two checkpoints; a stage that returns early still takes its exit checkpoint, and a stage that *throws* deliberately does not, because a checkpoint on the way out could only replace the exception the report has to name. Items 2 and 3 are `CheckpointCounter` (`PerRow`, `PerEntry`, `Every`), whose interval is a function of units counted and never of elapsed time, so the positions at which a run checkpoints do not vary between runs (FS-00 §3 R4). Item 4's per-page and per-decode checkpoints are single `Checkpoint` calls at the site that knows a page or a decode finished — `PartialOutputScope` takes the per-page one. `GuardedXmlReader` keeps its own node counter, which predates the type and is the one interval FS-12 names for XML nodes specifically.

## 7. Memory soft cap mechanism

Applied only when `MaxMemoryBytes` is set:

1. At each checkpoint, sample `usage = Environment.WorkingSet` (captures managed heap and native Skia/HarfBuzz/engine allocations alike). The member is `Environment.WorkingSet`, not `WorkingSet64`; the only other route to that number is `System.Diagnostics.Process`, which RENDLIO001 bans outright (§13).
2. If `usage > 0.9 × cap`: force one blocking, compacting Gen2 collection (`GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true)`) — rate-limited to at most once per 5 seconds — then re-sample. Whether *compacting* is the right choice is **OPEN-13**: measured, the collection raises the sampled number when the data near the cap is live.
3. If `usage > cap` after step 2 → `ResourceLimitException(Memory)` → W8110, exit 4.
4. Native pressure visibility: before each image decode, the expected buffer size (`width × height × 4` bytes) is registered via `AddTrackedNativeBytes`, which calls `GC.AddMemoryPressure` and pre-checks that `usage + expected ≤ cap`; the registration is released after the decode's IR op is emitted.

**Why the working set and not the GC heap (OPEN-1, resolved 2026-10-04).** Benchmarked on win-x64 and on linux-x64 inside a 1 GiB cgroup v2 container, over the two workloads the open decision named — a 90 MP (343 MiB) decode buffer, allocated once natively and once on the managed heap, and a 10M-cell retained model. Full tables in an internal design note. What decided it:

- `Environment.WorkingSet` and `Process.WorkingSet64` are the same counter — identical to the byte on Linux, within 1.7 MiB on Windows (the two reads are not simultaneous). The banned API buys nothing, so §13 costs this rule no accuracy.
- `GC.GetGCMemoryInfo().HeapSizeBytes` is **stale by construction**: it reports the last *completed* collection. With 343 MiB of managed pixels live and resident, both platforms reported `HeapSizeBytes` = 0.1 MiB — a 100% under-read at exactly the checkpoint that needed to fire. Any rule built on it is disqualified, with or without tracked native bytes added.
- `GC.GetTotalMemory(false) + tracked native` is current for managed memory but blind to native allocation that no one registered — Skia scratch surfaces, HarfBuzz buffers, font caches — since §7.4 registers decode buffers only. On Linux it read 0.1 MiB immediately after a release while the container was still charged 458 MiB.
- `GCMemoryInfo.MemoryLoadBytes` is machine- or container-wide, not per-process (58 GiB on the benchmark host). It cannot express a per-conversion cap.
- Reading cgroup `memory.current` directly is Linux-only and would put a `/sys/fs/cgroup` read in engine code for a number the portable member already bounds from above.

**Known conservatism, accepted.** Against the number a cgroup v2 container actually charges, the working set reads **high** by a near-constant ~21 MiB (+4…+6% at these sizes) — the safe direction: the cap fires before the container's OOM killer does. It also does not fall promptly after a large transient is released (unchanged at 365 MiB on Windows across the release of a 343 MiB buffer), so a run that peaks and frees is still measured near its peak. For a cap whose purpose is to bound the footprint an operator provisions for, measuring the peak is the intended behaviour, not a defect — but it is the reason W8110's message quotes the cap rather than claiming the process is currently using that much.

This is a soft cap: it bounds steady-state growth at checkpoint granularity; the hard backstop for a runaway spike between checkpoints is the host/container limit (the Docker image documentation tells operators to set one).

## 8. Timeout and watchdog

1. The deadline is `start + Timeout`, measured from conversion start with `Stopwatch`.
2. Checkpoints enforce it cooperatively (W8109, exit 4).
3. A watchdog timer fires at the deadline and cancels the governor's internal `CancellationTokenSource` — this catches code paths between checkpoints.
4. If the pipeline has not unwound within a 10-second grace period (a stuck native call), the watchdog thread itself deletes temp outputs (§10), writes the compat report with `result.status = "resource-limit"` if the report stream is still writable, and terminates the process with exit code 4.

**Implementation (normative).** Items 1–3 are `ResourceGovernor`'s. Item 4 is `ConversionWatchdog` in `src/Rendlio.Engine`, armed by §10's `OutputProtocol.Run` around the conversion body and disarmed with it: terminating the process is not something a library object a host may create several of gets to do, and the handler that composes it is the one that already owns the temp files to delete and the report to write. Its timer arms on the governor's own clock, so it measures the same deadline the checkpoints do rather than a second one that could disagree. Firing and disarming race by construction — a pipeline can finish unwinding in the same instant the grace expires — and the race is settled by one interlocked exchange, so the backstop runs whole or not at all. The report and the temp-file deletion are each isolated from the exit: item 4 qualifies the report with "if the report stream is still writable" and does not qualify the exit at all, so a second failure must not be able to leave the hung process alive. The W8109 the backstop reports comes from `ResourceLimitException.Timeout`, the single spelling §10 also uses.

## 9. Cancellation

A `CancellationToken` flows from the entry point (CLI Ctrl-C handler; sidecar HTTP request abort at M5; NuGet library caller at M4) through every stage, every guarded reader, every P/Invoke batch boundary, and the governor. Cancellation observed at any checkpoint runs the no-partial-output protocol and exits 4 with informational W8111 and `result.status = "resource-limit"`.

**Implementation (normative).** The entry point's end is `HostCancellation` in `src/Rendlio.Engine`: `Token` is what the governor takes as its host token, `Cancel()` is what a sidecar or library caller trips, and `ForConsoleInterrupt()` is the CLI's Ctrl-C handler. The console case is a factory rather than three lines at the call site because the handler has to set `ConsoleCancelEventArgs.Cancel = true` — without it the runtime tears the process down where it stands, mid-write, with a `.rendlio-partial` file on disk and no report, which is exactly the partial output §10 exists to prevent. A second interrupt does nothing further; FS-12 names no escalation, and one that killed the process would reintroduce what the first interrupt avoided. Cancellation has no counterpart to §8 item 4's backstop — OPEN-11.

## 10. Limit-hit behaviour — no partial output, ever

1. Every output document (PDF, PDF/A, each PNG page) is written to a temp name in the destination directory: `<output-name>.rendlio-partial` (fixed suffix — no randomness anywhere in the engine; a leftover from a crashed prior run is deleted before writing).
2. Only after the full document is written and flushed is it atomically renamed onto the final path (`File.Move`, overwrite). Multi-page PNG output renames only after all pages succeeded.
3. On any failure — limit, cancellation, internal error — all temp files are deleted in the top-level `finally`. A truncated document is never left behind and never silently emitted.
4. The compat report is still produced on failure (stdout or `--report` path, itself written temp-then-rename): `result.status = "resource-limit"`, `result.exitCode = 4`, and a W8xxx warning naming the limit, its configured value and the measured value.
5. Output to stdout is buffered fully in memory (counted against the memory cap) and emitted only on success.

**Implementation (normative).** The protocol is a primitive in `src/Rendlio.Engine`, not a habit each write site is trusted to keep:

```csharp
public sealed class PartialOutputScope : IDisposable   // items 1, 2, 3, 5
{
    public const string PartialSuffix = ".rendlio-partial";
    public PartialOutputScope(ResourceGovernor? governor);
    public static string PartialPathFor(string finalPath);
    public void Write(string finalPath, Action<Stream> writeDocument);   // temp file, flushed
    public void WriteBuffered(Stream destination, Action<Stream> writeDocument);  // item 5
    public void CommitAll();      // the renames — all of them or none
    public void Dispose();        // item 3's top-level finally
}

public static class OutputProtocol                     // items 3, 4
{
    public static ConversionOutcome Run(
        ReportBuilder builder, ReportEnvelope envelope,
        Func<PartialOutputScope, ReportEnvelope> convert,
        Action<CompatibilityReport> emitReport, ResourceGovernor? governor = null);
    public static void WriteReportFile(string reportPath, CompatibilityReport report);
}
```

There is exactly one write site: FS-10's convert path supplies the conversion body and the report destination, and owns nothing else about the file system. Three consequences follow from the shape rather than from discipline:

- The body cannot promote anything — `Run` owns `CommitAll`, which is what makes multi-page PNG output all-or-nothing (item 2).
- `Run` never rethrows a conversion failure: a `ResourceLimitException` or `InvalidContainerException` becomes the `GuardFault` its report entry needs, a cancellation becomes W8111, anything else becomes exit 5, and the report is emitted on every one of those paths (item 4). The exception itself travels out on `ConversionOutcome.Failure`, so nothing is swallowed and no defined error is downgraded.
- The report file is written through the same scope with **no** governor: the limit that ended the run must not be able to refuse the explanation as well.

Item 4 is unconditional, which constrains two things beyond the happy path. A message table that cannot spell the failure's W-code — a host that composed `ReportBuilder` without the FS-12 table — must not cost the report: the report is emitted first (its `resource-limit` verdict and exit code come from the terminal condition, not from the warning) and the table defect is raised afterwards, so the destination is never left with an exception and nothing to read. And a temp file's handle is closed explicitly rather than by a `using`, because a `using`'s implicit flush can throw *over* the `ResourceLimitException` being unwound and would file a limit as an internal error.

An `OperationCanceledException` observed once the deadline has passed is reported as W8109, not W8111 — item 3 of §8 cancels the governor's own token at the deadline, so between checkpoints a timeout *arrives* as a cancellation, and §8 item 2 says what it must be called. Both call sites take that entry from `ResourceLimitException.Timeout(TimeSpan)`, the single place W8109's code, severity, terminal condition and seconds argument are decided; §6's `Checkpoint` throws exactly what §10's handler reports.

Output paths are compared case-**insensitively** when deciding whether two documents would collide, and when refusing an output that already carries the temp suffix. Case folding is a property of the volume, not of the platform, so a platform test would still miss a case-insensitive volume on Linux or macOS; and where case folds, two outputs differing only in case share one temp file, which turns item 1's pre-write delete into the destruction of a document that was already flushed.

**A refused rename or delete.** The operating system refuses these operations for reasons that have nothing to do with the output. On Windows, `MoveFileEx` with `MOVEFILE_REPLACE_EXISTING` returns `ERROR_ACCESS_DENIED` for as long as *any* process holds the **destination** open without `FILE_SHARE_DELETE` — a real-time scanner reading the file the run has just written, a sync client, a viewer with the previous output still open — and the same lock refuses the temp-file deletes of items 1 and 3. A single attempt therefore cannot keep item 2's promise that a re-run replaces its own previous output, nor item 3's promise that no `.rendlio-partial` is left behind. Every rename and every delete in the protocol is retried while the refusal looks like a lock: **4 retries, 10 ms doubling to 80 ms, so at most 150 ms of added wait per refused operation**, after which the last attempt's exception propagates unchanged. Consequences, all deliberate:

- A refusal that is *not* about a lock is not retried, because waiting cannot change it: a missing source (the half-promoted-set path of OPEN-9), a missing directory, a path too long.
- A refusal that is permanent but indistinguishable — a read-only destination, a directory in the way of an output — pays the whole budget before failing exactly as it failed before. Managed code sees one exception type for the lock and for the verdict, so the alternative is missing the case this exists to catch.
- The budget is per operation, so §10.3's cleanup of a set whose temp files are *all* held pays it once per file. §8 item 4 gives the watchdog ten seconds of grace, which bounds how large a set that stays acceptable for.

The schedule, and whether a destination that stays locked deserves a W-code of its own rather than exit 5, are the **documented fallback** until OPEN-10 settles them: §10 legislates the protocol and is silent on its timing.

## 11. Image decode guarding (M1S, with raster images)

1. Count images per sheet during drawing parse; images beyond `RENDLIO_MAX_IMAGES_PER_SHEET` → W8105, exit 4.
2. Before decoding, query dimensions from the codec header only (codec header read — `Rendlio.Ir.ImageHeader`; no pixel decode). If `width × height > RENDLIO_MAX_IMAGE_PIXELS`, the image is **not decoded**: nothing is drawn in its rectangle, a W8106 warning is emitted, and an `F-SEC-image-guard` occurrence with status `skipped` and location is recorded. Conversion continues, exit ≥ 1. (Skip-vs-abort is OPEN-3.)

**The reader named in item 2 is first-party, and the rule is unchanged by that.** An earlier draft of the parenthesis named SkiaSharp's `SKCodec` bounds query, which this guard cannot call: it runs in the parse stage, `Rendlio.Ooxml` carries no SkiaSharp reference and FS-00 §4 does not let it gain one. `Rendlio.Ir.ImageHeader.TryRead` reads a PNG `IHDR` or a JPEG `SOFn` out of the encoded bytes, stopping at the first `IDAT` and at `SOS` respectively, and never throws — the input is attacker-controlled by §2, so a throw here would be the denial of service this clause exists to prevent. What is multiplied, and against what, does not move.
3. Decoded pixel buffers are registered with the governor (§7.4) before allocation.
4. **Skia's** image codecs are not fuzzed: mitigation is CVE tracking (§15.4) plus the pre-decode caps above. That clause is about whose code it is, not about what the format is, and it does not reach the two image paths this repository owns — item 2's `Rendlio.Ir.ImageHeader` and FS-07 §6's `Rendlio.Ir.PngDecoder` are both fuzzed, as `fuzz-image-header` and `fuzz-png-decode` in §14.1's table, and §14.3 item 3 is where that line is drawn. What stays Skia's: **JPEG pixel decoding**, which is in the PNG back-end and nowhere else, and the BMP/GIF/TIFF transcode of FS-01's `F-IMG-transcode`.

## 12. Font trust domains

1. Parsed font sources, exhaustively: bundled fonts shipped in the Rendlio package; fonts in the configured user fonts directory; system fonts via the platform enumeration that SkiaSharp uses.
2. No font data is ever read from the input workbook. There is no code path from input bytes to HarfBuzz/Skia font parsing.
3. The user fonts directory is the user's own trust domain — the user controls its contents exactly as they control system font installation; Rendlio documents this explicitly rather than pretending to sandbox it.
4. Under `RENDLIO_SANDBOX=1`, the user fonts directory and system fonts are both hard-disabled: only bundled fonts are loadable (§16).

## 13. Static enforcement — Rendlio.Analyzers

Shipped as a project-referenced Roslyn analyzer package, severity **error**, enforced in CI on all `Rendlio.*` projects except tests and `Rendlio.Harness`.

**RENDLIO001 — banned API used in engine code.** Bans, exhaustively:

| Banned | Rationale |
|---|---|
| `System.Diagnostics.Process` (all members, including `Process.Start`) | No process spawning anywhere in the engine |
| `System.Reflection.Emit.*`, `System.Reflection.Assembly.Load` / `LoadFrom` / `LoadFile`, `System.Runtime.Loader.AssemblyLoadContext.LoadFromStream` | No dynamic code |
| `System.Activator.CreateInstance(string, ...)`, `System.Type.GetType(string)` | No reflection over input-derived type names |
| `System.Net.*` (`Sockets`, `Http`, `WebRequest`, `Dns`) | Zero network I/O; zero phone-home |

**RENDLIO005 — unguarded XML reader creation.** `XmlReader.Create` (and `XDocument` loading) is legal only inside `GuardedXml` (§4); matches FS-00 §9.

`DllImport`/`LibraryImport` declarations are permitted only in `Rendlio.Text` (Skia/HarfBuzz, via their published bindings) and `Rendlio.Recalc` (the shim ABI, FS-11 §5) — enforced by the same analyzer package (RENDLIO001 scope rule).

## 14. Fuzzing plan

1. **Engine targets (SharpFuzz/libFuzzer):**

The **Harness target** column is the name the harness, the `fuzz-nightly.yml` matrix and the seed directory `spec/fuzz-seeds/<name>/` all use; the row name here stays the spec's. Every row carries its harness name whether or not the target exists yet — including the M1S one, whose name is reserved rather than used — because the name is the contract those three places share, and a spec row with no harness name is how `fuzz-xml-workbook` came to be missing from the matrix for a while. Implementation state lives in the **State** column instead, and is the one thing that varies:

- `live` — the harness exposes the target, it has committed seeds, and the nightly job fuzzes it.
- `pending` — named and reserved, no entry point yet. It stays in the matrix (see below) and the nightly job skips it with a warning rather than failing.
- `M1S` — outside the M1 programme entirely; not in the matrix. **No row is in this state today**: `fuzz-xml-chart` was the only one, and it went `live` when FS-05 §1–§2 gave a chart part a parser rather than a stream. The state and the rules written against it stand — the matrix invariant below is stated over the column, not over today's rows.

**The matrix invariant.** `.github/workflows/fuzz-nightly.yml`'s `target:` matrix is exactly the **Harness target** column of the rows whose State is not `M1S` — the twelve M1 targets below, no more and no fewer. It is not "whatever the harness happens to expose": a pending row belongs in the matrix so its absence is visible every night, and an M1S row does not. `tests/Rendlio.Fuzz.Tests` asserts this table against the matrix, the harness registry and the seed directories on every PR.

| Target | Harness target | State | Module under test | Input |
|---|---|---|---|---|
| fuzz-zip | `OoxmlPackage` | live | Guarded ZIP/OPC walker (§3) | Raw container bytes |
| fuzz-xml-workbook | `WorkbookXml` | live | `xl/workbook.xml` parser | Part bytes |
| fuzz-xml-sheet | `SheetXml` | live | `xl/worksheets/sheetN.xml` parser | Part bytes |
| fuzz-xml-styles | `StylesXml` | live | `xl/styles.xml` parser | Part bytes |
| fuzz-xml-sst | `SharedStrings` | live | `xl/sharedStrings.xml` parser | Part bytes |
| fuzz-xml-calcchain | `CalcChainXml` | live | `xl/calcChain.xml` parser | Part bytes |
| fuzz-xml-drawing | `DrawingXml` | live | DrawingML anchor parser | Part bytes |
| fuzz-numfmt | `NumberFormatParser` | live | Rendlio.NumberFormats format-string parser | Format code strings |
| fuzz-png-decode | `PngDecode` | live | `Rendlio.Ir.PngDecoder` — FS-07 §6's first-party PNG 1.2 decode | Encoded image bytes |
| fuzz-image-header | `ImageHeader` | live | `Rendlio.Ir.ImageHeader` — §11.2's pre-decode header read, both codecs | Encoded image bytes |
| fuzz-svg | `SvgTranslate` | pending | FS-01 §2.1.1's first-party SVG-subset → IR translator (ADR-020) | `xl/media/*.svg` part bytes |
| fuzz-xml-chart | `ChartXml` | live | Chart parser (FS-05 §12's detection pass and §1–§2's model read) | Part bytes |

Until FS-01's part parsers exist, the six part-bytes targets drive `GuardedXml` (§4) rather than a parser — the boundary those parsers will sit behind. Read `fuzz-xml-drawing` that way in particular: no DrawingML anchor parser exists, so the target fuzzes the §4 guard over the bytes one will be handed, on a seed shaped like the part it will be handed. `fuzz-xml-chart` is the one that is not read that way: FS-05 §12's detection pass and §1–§2's model read both exist, and the target drives both behind the same guard, which is why its declared-refusal set is the guards' alone — an `XmlException` escaping it would mean a parse failure reached a caller §12 promises will never see one. Each target refuses input only through the exception types the FS declares for its path (§1.4); anything else escaping is the finding. Harness contract: `tests/Rendlio.Fuzz/README.md`; dependency: `docs/adr/005-sharpfuzz-fuzzing.md`.

**The two image rows are the ones this repository's own code stands behind, which is why item 3's non-target clause does not reach them.** `PngDecode` drives FS-07 §6's decoder and `ImageHeader` drives §11.2's header read: both are first-party, both parse bytes an attacker put in the workbook (§2), and neither has a guard in front of it — §11.2's guard *is* one of them. Their declared refusal sets say the difference: FS-07 §6's decoder answers a malformed image with `InvalidDataException` and nothing else, so `PngDecode` declares exactly that one type, while `ImageHeader.TryRead` is specified never to throw at all, so `fuzz-image-header`'s declared set is **empty** and every exception out of it is the finding. Their seeds are encoded image bytes, and `spec/fixtures/**` holds exactly one — the PNG inside FS-08's `IR/zorder-standard` golden; `spec/fuzz-seeds/README.md` records why the rest are generated.

`fuzz-numfmt` is the one row whose input is not bytes, and was the first with no guard in front of it. Its harness reinterprets the input as UTF-16 code units — little-endian, ill-formed sequences included, because a `string` is a code-unit sequence and a lone surrogate in a format code is input rather than a crash — and drives FS-02 §5's `Compile` plus `Format` over one value of each of FS-01 §4.3's five kinds. There is nothing for a guard to stand in for, because FS-02 answers hostile input by returning rather than by throwing: §5 step 6 records a W2101 diagnostic and substitutes the compiled `General` program on any grammar violation, and §4's 255-unit limit is the same shape under W2109. So this target's declared refusal set is empty apart from the FS-02 front's own staged-path throws, and its hostile seeds are checked against `CompiledFormat.Diagnostics` rather than against an exception type. It went `live` with FS-02's compiler; the row was `pending` while `src/Rendlio.NumberFormats` was an empty project.

**`fuzz-svg` is the one row here left `pending` at M1, and it is what the state was defined for** — the gap between the FS edit that names a target and the commit that implements it. RE-1226 wrote FS-01 §2.1.1 and ADR-020 without writing a line of the translator, deliberately; the row is in the matrix from that moment so its absence is visible every night, the harness exposes no `SvgTranslate` entry point, and the nightly job skips it with a warning. A seed directory of its own under `spec/fuzz-seeds/` is not created here either: §14.2 seeds a corpus from `spec/fixtures/**`, and the fixture the translator's own change mints is where the seeds come from. The translator child flips the state to `live` and lands entry point, seeds and fixture together. `tests/Rendlio.Fuzz.Tests` asserts the pending contract in both directions whether or not a row is currently in that state.

**Why the translator is a fuzz target at all**, when §14.3 makes image codecs an explicit non-target: it is first-party code reading attacker-controlled markup, which is the category every other row here is in, and it is the only one whose input is a *vector* document — a path grammar with unbounded coordinate counts, a CSS cascade, and `use`/`symbol` references that can be made to point at each other. ADR-020 §B.1 declined a third-party SVG library, so there is no upstream fuzzing programme standing behind this parser the way FS-11's vendor stands behind the formula evaluator.

2. **Corpora.** Seeded from `spec/fixtures/**` (extracted parts), plus the minimised crash corpus committed under `spec/fuzz-corpus/`. New crashes are minimised and committed as regression seeds. Both trees are `-text` in `.gitattributes`, so a seed's bytes are identical on every checkout.
3. **Explicit non-targets.** **Skia's** image codecs are not fuzzed by Rendlio — they are tracked via CVE monitoring (§15.4) plus §11.2's pre-decode caps. That clause is about whose code it is, not about what the format is, and two image paths are ours: `Rendlio.Ir.PngDecoder` (FS-07 §6 — first-party because the two back-ends must decode one PNG to one set of samples, FS-07 §11) and `Rendlio.Ir.ImageHeader` (§11.2's header read). Both are fuzzed, as `fuzz-png-decode` and `fuzz-image-header` in §14.1's table. What stays out: **JPEG pixel decoding**, which is SkiaSharp's in the PNG back-end and nowhere else, and BMP/GIF/TIFF, which FS-01's `F-IMG-transcode` turns into PNG before any of this. The formula parser/evaluator belongs to the recalc engine vendor and is fuzzed upstream, **and is reached in default mode by formatting evaluation** (FS-11 §2.7), not only under `--recalculate=strict-v1`: a hostile workbook needs no flag to put a `cfRule` formula in front of it. Rendlio's protection is unchanged in kind and is what that reach rests on — the per-rule preflight and the structural caps (FS-11 §2.7 (c), §3.2), the (rule × cell) budget of FS-04 §8, this module's §8 watchdog, and FS-11 §5.4's isolation, under which the engine is compiled without file-system, clock, RNG or network capabilities.
4. **CI schedule.** Nightly job, 4-hour total budget split across targets on **Linux runners only** — `.github/workflows/fuzz-nightly.yml`, one matrix job per target at `BUDGET_MINUTES` (default 120) each, hard job ceiling 235 minutes. Runner choice is OPEN-4, resolved: Linux only, no Windows-native leg. The job is **disarmed** until the repository variable `NIGHTLY_ENABLED` is set to `true`, which is gated on the self-hosted runner and the minutes budget; arming it is an ops decision, not a code change. Procedure, preconditions and the throughput measurements behind OPEN-4: `docs/internal/fuzzing-ops.md`.
5. **Crash triage SLA.** Every fuzz crash is filed within 24 hours with its repro input; security-impact assessment within 48 hours; the fix ships **before the next release** — an open fuzz crash is a release blocker. Open crashes are tracked in `spec/fuzz-crashes.json`, which is the machine-readable ledger the weekly status artifact counts (§14.6); a crash cannot be recorded by committing its bytes alone, because `spec/fuzz-corpus/` is replayed on every PR and an *open* crash there would fail the build. The runbook — who files, what a filing contains, what the two clocks are measured from — is `docs/internal/fuzzing-ops.md`.
6. **Weekly status artifact.** `.github/workflows/security-status.yml` runs `tools/sec-status` every Friday (and on demand) and uploads `security-status.json`: the SEC feature/fixture coverage and the open-crash count with the age of the oldest, measured against the two SLA clocks above. It is produced by CI from the committed trees, never hand-computed — the Friday scoreboard copies it.

## 15. Supply chain

1. **Lockfiles.** NuGet `packages.lock.json` in every project; CI restores in locked mode — keyed on `RENDLIO_LOCKED_RESTORE`, which every workflow in `.github/workflows/` declares and all of them but one set to true, and never on the ambient `GITHUB_ACTIONS`, which is also true inside Dependabot's updater container and there made every computed bump fail `NU1004` against the lock files that bump had just invalidated (RE-1288). Locked mode belongs to the pull request, not to the tool that writes one — which obliges this repository to produce a pull request that *can* be verified, and the one workflow that declares the switch false is what does it (§15.2). That workflow holds `contents: write` and `actions: write` while restoring package versions nobody has reviewed yet, which is a scope `build.yml` declines by taking `contents: read`; what keeps it narrow is recorded beside it — a job gate naming `dependabot[bot]`, a check that refuses to commit anything but a `packages.lock.json`, and a refusal to run against the default branch. The recalc shim's `Cargo.lock` is checked in; native libraries are built by Rendlio CI from pinned upstream tags, never taken as third-party binaries. The pin is a **tag and the commit it resolved to**, so a moved tag is visible rather than silent, and the tree the lock file resolves is attested crate by crate in `spec/dependency-policy.json`'s `nativeComponents` (§15.6, FS-00 §5). First pin: ADR-019's Formualizer `v0.9.3`.
2. **Dependabot.** Weekly update PRs for NuGet, Cargo, and GitHub Actions; security advisories act immediately. A Cargo bump lands red at the licence gate until the `nativeComponents` attestation moves with it, which is what makes the ecosystem worth running rather than a stream of unreviewable version edits.
   **A NuGet bump's lock files are regenerated by this repository, not by the updater** — `.github/workflows/dependabot-lockfiles.yml`, the one workflow that restores unlocked (RE-1320). The updater cannot write lock files §15.1's locked restore accepts, and run 34895955757 — the first `nuget` run ever to reach a pull request — measured both reasons. It evaluates a project one target framework at a time, so the `packages.lock.json` it commits for a multi-targeted project carries one of `net8.0`/`net10.0` and `NU1004` reads the framework-set mismatch; and it rewrites lock files only for projects that reference a bumped package **directly**, so a project reaching one through a `ProjectReference` keeps a `CentralTransitive` entry pinning the old version and fails `NU1004` in a file the pull request never touched. Five of that run's six pull requests were red at `Restore`, on `build` and `apps-ci` alike; the green one bumps packages reached only by `src/Rendlio.Analyzers`, which is single-TFM. Neither cause is addressable from `dependabot.yml` — the updater has no multi-framework and no whole-solution knob — so the workflow checks the dependency branch out, restores the three solutions `build.yml` restores (unlocked, whole-solution, force-evaluated, which is what regenerates every target framework of every project including the ones no bump names), **verifies that the locked restore then passes against what it wrote**, pushes the lock files back, and then **dispatches `build.yml` and `apps-ci.yml` on the branch**. That last step is load-bearing rather than tidy: GitHub raises no workflow run from an event generated with the built-in `GITHUB_TOKEN`, so the push produces no `synchronize` event, the two `on: pull_request` runs that already read the lock files the updater wrote are never asked again, and the corrected head would otherwise carry no check runs at all — which to a branch-protection rule is permanently pending rather than red. `workflow_dispatch` is the documented exception to that rule, and both workflows declare one for this caller. Without that whole sequence every bump touching a multi-targeted project or a transitive consumer needs a human to regenerate the lock tree before CI can read the pull request at all, and this section's "security advisories act immediately" is not deliverable.
3. **SBOM.** A CycloneDX SBOM is generated for every release (CLI, Docker image, NuGet packages) and published alongside the artifacts. It is also generated on every ordinary build and uploaded as the `sbom-cyclonedx` CI artifact, so one exists before the first release; the release BOM excludes dev dependencies, the build BOM does not. Tool and licence: ADR-006.
   The generator enumerates the **NuGet graph**, so a third-party file vendored into the tree and shipped as an `EmbeddedResource` appears in nothing it writes — and neither does a crate compiled into a native library. Both BOMs therefore get a second step — `licence-gate sbom-merge` — which splices in the components `spec/dependency-policy.json` declares under `vendoredAssets`, one CycloneDX `file` entry per file, carrying the SPDX licence id, the supplier and originator, the upstream commit and path, and the SHA-256 read from the component's own provenance manifest; and the components it declares under `nativeComponents`, one `library` entry per native library carrying its upstream pin and RID list, plus one `library` entry per attested crate carrying its `pkg:cargo/<name>@<version>` purl and SPDX id — which is what lets a consumer's scanner match the crate tree against the RustSec advisory database. Each step then asserts the merged vendored components are present, so a BOM that lost that half fails the build instead of being uploaded as evidence. First instance: FS-06 §2's OFL font faces and their licence texts (ADR-011, widened by ADR-018); the native half has no occupant until FS-11 §5.1's shim lands (ADR-019).
4. **CVE tracking.** SkiaSharp/HarfBuzzSharp advisories are monitored (GitHub advisory feeds); a CVE affecting a shipped release triggers a patch release. Monthly dependency review regardless.
5. **Signing.** All release artifacts (CLI archives, Docker image, NuGet packages, SBOMs) are cosign-signed; verification instructions ship in the docs. Key strategy (keyless OIDC vs Rendlio-held key) is OPEN-5.
6. **Licence policy gate.** CI fails on any dependency outside MIT/Apache-2.0/BSD/OFL, plus `CC0-1.0` for public-domain dedications (shared contract with FS-00 §5, which carries the argument; GPL/AGPL/LGPL, share-alike `CC-BY-SA-*`, iText, HyperFormula banned). PdfPig is harness-only; veraPDF is CI-only; neither ships in the product.
   Implemented by `tools/licence-gate` (ADR-007), driven by `spec/dependency-policy.json`, run by `build.yml` before the build on every PR and push to `main`. It covers transitive dependencies and `Directory.Packages.props` pins, requires a recorded licence attestation per package (fail-closed on anything unrecorded), cross-checks each attestation against the restored package's own nuspec so a relicensing cannot pass on a stale record, and *executes* both exceptions above as graph assertions rather than describing them: PdfPig appears only inside the `tests/Rendlio.Harness*` family's dependency graph, and veraPDF may not appear as a NuGet dependency of anything — least of all a `src/Rendlio.*` project. That family is `spec/dependency-policy.json`'s `projects` list for PdfPig, widened past `tests/Rendlio.Harness` alone when FS-13 §3's PDF reader moved into `tests/Rendlio.Harness.Pipeline` (ADR-012's amendment); it is held to this sentence by a `licence-gate.Tests` assertion rather than enumerated here, because a second transcription is a second thing to go stale. It also polices the third-party files this repo vendors rather than restores (FS-00 §5, `docs/DEVELOPMENT.md` §5): each is declared in the same policy file with its SPDX licence, its `evidence` and the provenance manifest carrying its hashes, the gate asserts the declaration and the manifest describe the same files, and a `*.icc`/`*.icm`/`*.otf`/`*.ttc`/`*.ttf` under `src/**` that no entry declares fails the build — the inverse check, without which a section nobody must update stops describing the tree. That extension list is a maintained thing rather than a font rule — ADR-016 added `.icc`/`.icm` for FS-07 §7 row 3's bundled sRGB profile — so this sentence is held to the scanner's own list by a `licence-gate.Tests` assertion instead of restating it on trust. It also polices the crate trees behind the native libraries this repo builds (FS-11 §5, §15.1 above): each is declared in the same policy file under `nativeComponents` with its upstream pin, its SPDX id, its `evidence` and one attested row per crate, and the gate reads that component's committed `Cargo.lock` and crate-licence snapshot and fails on a crate the lock resolves and the attestation omits, on an attested licence outside the allowed set or in a banned family, on a crate whose own declared expression does not permit the branch attested, and on a lock and a snapshot describing different crate sets — plus, as the inverse check, on any `Cargo.lock` in the tree that no entry names — the whole tree, where the vendored sweep above is scoped to `src/**`, minus the spike probes' scratch under the unpublished discovery notes, which ADR-019 decision 7 tells a version bump to re-run and which ships nothing — without which a `nativeComponents` nobody must update would stop describing the tree the first time a crate tree arrived. Its `self-test` verb injects a GPL package, an iText package, a PdfPig outside the harness, a veraPDF dependency, an undeclared vendored font and an unnamed crate tree into the real graph and the real tree on every build, so the gate's non-vacuity is evidence rather than assertion. Full contract, including the DEP001–DEP018 codes: `tools/licence-gate/README.md`.

## 16. Sandbox mode — `RENDLIO_SANDBOX=1` (playground builds)

Read once at process start. When set, the engine additionally hard-disables:

1. the user fonts directory option (any fonts-dir flag → W8112, exit 3);
2. system font enumeration — bundled fonts only;
3. `--recalculate=strict-v1` (W8112, exit 3);
4. any future network-adjacent feature, categorically (the deny-list is in code next to the flag so every new feature must consciously pass it);
5. and tightens defaults: timeout 60 s; the playground host also sets `RENDLIO_MAX_MEMORY` and a lower `RENDLIO_MAX_FILE_SIZE` via environment.

**Formatting evaluation (FS-11 §2.7) STAYS AVAILABLE under the sandbox.** It is not a sixth item of the list above and is not a deny-list row: item 3 denies one *value* of `--recalculate`, and §2.7 runs in `off` mode, which item 3 leaves available and which is the only mode the sandbox permits at all. Three bounds already apply to it unchanged — FS-04 §8's (rule × cell) budget, this module's §8 watchdog and §9 cancellation, and FS-11 §5.4's isolation, under which the engine has no file-system, clock, RNG or network path — so the sandbox gains nothing by refusing it and loses the thing it exists to show: the playground is where an operator sees a dated template render its own conditional formatting, and a sandboxed playground that refused every `cfRule` formula would demonstrate the opposite of the product. The asymmetry with item 3 is deliberate and is the reason both can be true: `strict-v1` substitutes *cell values* computed by a native library over a hostile file's whole dependency closure, while §2.7 substitutes nothing and is bounded per rule by a published profile. This is a ruling, recorded here rather than left to each host; it is flagged for the operator to overturn, and overturning it is one deny-list row plus the sentence above.

The playground (marketing site, M2) wraps this sandboxed CLI; the sandbox flag is engine-level, so the same protection is available to any user embedding Rendlio in an untrusted-upload path.

Implemented by `SandboxPolicy` in `Rendlio.Ooxml`: the flag (read once, through a single reader shared with the §5 default selection), the item-4 deny-list as data, and the two font capabilities item 1 and item 2 take away — stated as capabilities as well as deny-list rows because `RENDLIO_FONTS_DIR` reaches the resolver through the environment (FS-06 §1 step 1), not only through a flag an option parser sees. A refusal is a W8112 `GuardFault`, one per refused option; the option's spelling in the message is the refused thing, so a value-scoped row reads `--recalculate=strict-v1` and never `--recalculate` (which stays available in `off` mode).

## Feature registry entries

| id | title | milestone |
|---|---|---|
| F-SEC-zip-guard | Guarded ZIP/OPC container walk (traversal, bombs, structure checks) | M1 |
| F-SEC-xml-guard | Hardened XML parsing (DTD prohibited, depth cap, streaming) | M1 |
| F-SEC-limits | Quantitative resource-limit registry with env/CLI overrides | M1 |
| F-SEC-timeout | Wall-clock timeout with watchdog backstop | M1 |
| F-SEC-memory-cap | Cooperative memory soft cap | M1 |
| F-SEC-cancellation | CancellationToken through all pipeline stages | M1 |
| F-SEC-sandbox | Sandbox mode (`RENDLIO_SANDBOX=1`) | M1 |
| F-SEC-image-guard | Pre-decode image bounds check and per-sheet count cap | M1S |
| F-SEC-hyperlink-scheme | Hyperlink scheme allowlist in PDF output | M4 |
| F-SEC-encrypted | Encrypted / CFB workbook containers (detected M1, rejected; never decrypted) | OUT |

## Warning codes

| Code | Severity | Message template | When | Exit |
|---|---|---|---|---|
| W8001 | error | "Input file is {size} bytes; limit is {max} (RENDLIO_MAX_FILE_SIZE)" | Pre-open size check | 4 |
| W8002 | error | "Archive has {n} entries; limit is {max} (RENDLIO_MAX_ZIP_ENTRIES)" | Central directory read | 4 |
| W8003 | error | "Total uncompressed size exceeds {max} bytes (RENDLIO_MAX_UNCOMPRESSED_TOTAL)" | Streaming decompression | 4 |
| W8004 | error | "Entry '{part}' exceeds compression ratio {max}:1 (RENDLIO_MAX_COMPRESSION_RATIO)" | Streaming decompression, past 1 MiB floor | 4 |
| W8005 | error | "Invalid OPC part name '{name}' (traversal or malformed)" | Part-name validation (§3.2) | 3 |
| W8006 | error | "Duplicate OPC part name '{name}'" | Part-name validation | 3 |
| W8007 | error | "ZIP local header does not match central directory for '{part}'" | Header cross-check | 3 |
| W8008 | error | "Unsupported ZIP feature: {feature} (encryption, multi-disk, or compression method)" | Central directory read | 3 |
| W8009 | error | "XML DOCTYPE/DTD content is prohibited (part '{part}')" | Guarded XML reader | 3 |
| W8010 | error | "XML depth exceeds {max} in part '{part}' (RENDLIO_MAX_XML_DEPTH)" | Guarded XML reader | 4 |
| W8013 | error | "Entry '{part}' exceeds the per-entry uncompressed cap {max} (RENDLIO_MAX_ENTRY_UNCOMPRESSED)" | Streaming decompression | 4 |
| W8014 | error | "Entry '{part}' does not hold a decodable deflate stream (damaged or truncated container)" | Streaming decompression: the payload does not decode, or decodes to a length other than the entry declares | 3 |
| W8101 | error | "Shared string count exceeds {max} (RENDLIO_MAX_SHARED_STRINGS)" | sharedStrings parse | 4 |
| W8102 | error | "String longer than {max} characters in part '{part}' (RENDLIO_MAX_STRING_LENGTH)" | Guarded XML reader | 4 |
| W8103 | error | "Style record count exceeds {max} (RENDLIO_MAX_STYLES)" | styles.xml parse | 4 |
| W8104 | error | "Merged range count exceeds {max} (RENDLIO_MAX_MERGED_RANGES)" | Sheet parse | 4 |
| W8105 | error | "Sheet '{sheet}' has more than {max} images (RENDLIO_MAX_IMAGES_PER_SHEET)" | Drawing parse | 4 |
| W8106 | warn | "Image '{objectId}' on sheet '{sheet}' is {w}x{h} px, over the {max}-pixel decode cap; skipped" | Pre-decode bounds check | ≥ 1, continues |
| W8107 | error | "Workbook has {n} sheets; limit is {max} (RENDLIO_MAX_SHEETS)" | workbook.xml parse | 4 |
| W8108 | error | "Used range totals {n} cells; limit is {max} (RENDLIO_MAX_CELLS)" | Dimension accounting during parse | 4 |
| W8109 | error | "Conversion exceeded the {t}-second timeout" | Governor / watchdog | 4 |
| W8110 | error | "Memory use exceeded the {max}-byte cap" | Governor memory check | 4 |
| W8111 | info | "Conversion cancelled by host request" | Cancellation observed | 4 |
| W8112 | error | "Option '{option}' is disabled in sandbox mode" | `RENDLIO_SANDBOX=1` option validation | 3 |
| W8113 | error | "Pagination reached {n} pages; limit is {max} (RENDLIO_MAX_PAGES)" | Layout (FS-03 §6.3), per print area, before its pages are materialised | 4 |
| W8114 | error | "Print-area grids total {n} rows and columns; limit is {max} (RENDLIO_MAX_GRID_ENTRIES)" | Layout (FS-03 §6.3), per sheet, before the first of its grids is built | 4 |

## Fixtures

Under `spec/fixtures/SEC/<fixture-id>/`. Hostile inputs too large or too dangerous to commit are generated at test run by `Rendlio.Harness.HostileFileFactory`; each such fixture directory holds `README.md` plus `gen.json` (generator parameters) instead of `input.xlsx`; the keys that file carries are recorded in `docs/FEATURE-REGISTRY-TOOLING.md` §6.5, which is also where REG004 admits the shape. A row another module enforces is generated beside that module's tests instead, and its `gen.json` names the generator — `SEC-page-explosion`'s is `Rendlio.Layout.Tests.PageExplosionFixture` and `SEC-grid-explosion`'s is `Rendlio.Layout.Tests.GridExplosionFixture`, because the refusal each asserts is reachable only from the assembly that can drive the layout stage. Common assertions for abort fixtures: correct exit code and W-code, `result.status = "resource-limit"` or `"invalid-input"`, and **no output file exists** (including no `.rendlio-partial` leftovers).

**Every hostile part is declared (normative).** A fixture whose hostility lives *inside a part* rather than in the archive around it must declare that part — a `[Content_Types].xml` override and a relationship reaching it — unless the part is one of the names the package format fixes (`[Content_Types].xml`, the `_rels/` parts), which need no declaration because they are opened by name. §3.1's "on demand" rule is why: outside that short list, an entry nothing points at is never inflated and never reported. `SecFixtureTests` asserts each row twice for this reason: once through a rig that reads every ZIP entry, and once through a composition shaped like the pipeline's, which builds the FS-01 §2 part graph and reads only what it reaches. A row that passes the first and not the second is a fixture promising a refusal the product does not produce. **`SEC-total-bomb` is the single documented exception:** the run-wide cap needs more than 2 GB moved through one run, and the M1 part graph only ever inflates the workbook, its worksheets, the shared strings, the styles, the theme and — since FS-03 §14 landed — the drawings — so no legal arrangement of relationships reaches the cap at this milestone. That fixture's second assertion pins the exit-0 conversion it actually produces, and **OPEN-15** carries the question of what the run-wide cap should be exercised against.

| Fixture id | Exercises | Key assertions |
|---|---|---|
| SEC-zip-slip | Entry named `../../evil.xml` and `%2e%2e%2f` variant | W8005, exit 3 |
| SEC-duplicate-part | Two entries differing only in case for the same part | W8006, exit 3 |
| SEC-header-mismatch | Local header sizes forged vs central directory | W8007, exit 3 |
| SEC-zip-encrypted-entry | Entry with encryption flag set | W8008, exit 3 |
| SEC-undecodable-deflate | Entry declaring Deflate over bytes that are not one; both headers agree | W8014, exit 3, and *not* W8008 |
| SEC-ratio-bomb (generated) | 4 MiB entry inflating at 1027:1, past the 1000:1 cap | W8004, exit 4, no output |
| SEC-entry-bomb (generated) | Single entry inflating past 512 MiB at a legal ratio | W8013, exit 4, no output |
| SEC-total-bomb (generated) | Entries totalling > 2 GB uncompressed | W8003, exit 4 — through the read-every-part rig only; see the note below and OPEN-15 |
| SEC-xxe | `DOCTYPE` with external entity in sheet XML | W8009, exit 3 |
| SEC-billion-laughs | Recursive entity DTD in sharedStrings | W8009, exit 3 (rejected at DOCTYPE, no expansion) |
| SEC-deep-xml (generated) | 200-deep element nesting | W8010, exit 4 |
| SEC-sharedstrings-explosion (generated) | 3M `si` entries | W8101, exit 4 |
| SEC-styles-overflow (generated) | 70,000 `xf` records | W8103, exit 4 |
| SEC-merge-explosion (generated) | 150k merged ranges | W8104, exit 4 |
| SEC-string-too-long (generated) | 40,000-char cell string | W8102, exit 4 |
| SEC-image-100mp (generated, M1S) | 12,000×12,000 px PNG | W8106 warn; image absent from IR; conversion succeeds, exit 1 |
| SEC-images-count (generated, M1S) | 1,500 images on one sheet | W8105, exit 4 |
| SEC-cells-cap (generated) | Sparse sheet with 60M used-range cells | W8108, exit 4, graceful (no crash) |
| SEC-page-explosion (generated) | One-cell worksheet with an explicit print area over the whole addressable sheet (`$A$1:$XFD$1048576`) — T17 | W8113, exit 4, no output; refused when the area's strips and bands are cut, before any page is materialised, quoting the tens of millions of pages the area would have produced |
| SEC-grid-explosion (generated) | Worksheet holding `A1` and `A1048576` and stating `zeroHeight="1"`, with a print area that is a union of 2,500 full-height areas (`Sheet1!$A:$A`, repeated) — T18. The two cells put FS-01 §3's used range across the whole column, which is what leaves §4.1's whole-axis clip nothing to take off a member (FS-03 OPEN-48); on a one-cell sheet every member clips to `A1:A1` and the workbook converts — correctly — for 5,000 entries | W8114, exit 4, no output; refused when the sheet's rectangles and titles are decided, before the first of its grids is built, quoting the 2.6 × 10⁹ rows and columns the union would have materialised |
| SEC-timeout-1m-rows (generated) | Dense 1M-row sheet with `--timeout 2` | W8109, exit 4, temp files deleted |
| SEC-memory-cap (generated) | Conversion with `--max-memory` set low | W8110, exit 4 |
| SEC-cancel | Cancellation triggered mid-layout in harness | W8111, exit 4, temp files deleted |
| SEC-encrypted-cfb | CFB-magic file (encrypted OOXML) | FS-01 W1002, exit 3 (message names password protection) |
| SEC-not-a-zip | Random bytes | FS-01 W1001, exit 3 |
| SEC-sandbox-options | `RENDLIO_SANDBOX=1` with fonts-dir and `--recalculate=strict-v1` | W8112, exit 3 for each |

## Traceability

URS identifiers follow the signed URS numbering; the exact ID binding is verified in OPEN-6.

| URS ref | Requirement (abbreviated) | Covered by |
|---|---|---|
| URS-SEC-01 | Hostile-file limits with graceful failure | §2–§8, §10, limits table |
| URS-SEC-02 | No telemetry, no phone-home, no network I/O in the engine | §13 (RENDLIO001 net ban), §15 |
| URS-SEC-03 | Macros/VBA never executed; encrypted files never decrypted | Scope table (OUT), T15, F-SEC-encrypted |
| URS-NFR-01 | 500-page workbook < 60 s on 4 vCPU, ≤ 1 GB memory cap (M5) | §5 defaults, §7, M5 scope row |
| URS-REP-01 | Every non-faithful outcome reported; no silent approximation | §10.4, §11.2, warning table |
| URS-DET-01 | Deterministic output mode unaffected by resource machinery | §1.5, §10.1 |

## Open decisions

**Reading this table.** `State` is `open` (nobody has started), `measured` (evidence exists, decision pending) or `resolved` (encoded in this module), and a resolved state may carry the date it was closed. `Owner` names the front or role accountable for closing it; `—` means it has not been assigned one yet. A resolved row keeps its discovery task so the evidence behind the decision stays readable. FS-12 is the first module to carry these two columns; the other modules' tables are still three-column.

**Writing a `State` (normative).** State the standing of *the decision*, and name what ships by
name rather than by census. File counts, target counts and "X is still only a stub" are falsified
by any neighbouring front's merge, silently — this register has gone stale that way twice, once
from a renumber and once from a fuzz harness landing mid-rebase, and a stale row is worse than a
terse one because it is read as current. Where a cell must rest on something volatile, pin that
thing in `tests/Rendlio.Ooxml.Tests/Fs12OpenDecisionTests.cs` so the next merge turns a test red
instead of turning this table into fiction.

| # | State | Owner | Decision | Discovery task |
|---|---|---|---|---|
| OPEN-1 | resolved 2026-10-04 | governor front | Final memory measurement rule (working set vs GC heap + tracked native bytes) | **Closed: `Environment.WorkingSet`, kept as shipped** — it is the only candidate that is both current at checkpoint time and able to see native allocation. Benchmarked a ~90 MP image decode and a 10M-cell parse, recording `Environment.WorkingSet64`, `GC.GetGCMemoryInfo().HeapSizeBytes` and container-visible usage under Linux cgroup v2; the rationale is in §7 and the raw tables in an internal design note. Benchmark committed as `tools/fs12-probe memory`; re-run it if the sampler is ever revisited |
| OPEN-2 | **resolved** | container-guard front | Compression-ratio floor value | **Closed: floor confirmed at 1 MiB, cap re-tuned 200:1 → 1000:1.** Ratio detector run over every committed fixture, twelve constructed legal-extreme parts and 704 real workbooks (14,640 parts): zero false positives at the shipped pair, worst real-world ratio 22:1, worst legal-extreme ratio 786:1. The floor was shown not to be the knob that governs false positives — see §3.1 "Calibration of the ratio guard" and `docs/internal/discovery/OPEN-2-ratio-floor.md`. Residual shape question carried by OPEN-12. |
| OPEN-3 | open | rendering front | Image-over-pixel-cap: skip the image (current spec) vs abort the conversion | Ask 3 design partners whether a report-flagged missing image is acceptable output for their compliance flows; encode the answer, keep the other behaviour behind an env switch if demanded |
| OPEN-4 | resolved 2026-10-03 | security steward | Fuzzing infrastructure: SharpFuzz on Linux CI runners only, or add Windows-native jobs. **Resolved: Linux only — `ubuntu-latest` (self-hosted Linux once the runner exists), no Windows-native leg.** §14.4 and the `fuzz-nightly.yml` matrix carry the decision. | Prototyped and measured: `docs/internal/fuzzing-ops.md` §5 records the execs/sec comparison, the reproducibility result, and why the Windows arm cannot reach a usable rate |
| OPEN-5 | open | release front | Cosign strategy: keyless OIDC (CI identity) vs Rendlio-held long-lived key | Evaluate verification UX for offline/air-gapped users (who cannot reach the transparency log); decide and document the verification procedure |
| OPEN-6 | open | compliance front | Binding of the traceability table to final URS requirement IDs | Cross-check against the signed URS index; update table |
| OPEN-7 | resolved 2026-10-04 | container-guard front | W-code for an entry whose data is not a decodable deflate stream (§3.1; was W8008, exit 3) | **Closed: its own row, W8014, exit 3, with its own message template.** Measured at 20–26% of whole-file corruption outcomes against 5–6% for the features W8008 names, so the overload was hiding the more common of the two behind a message describing the rarer — see §3.1 "Undecodable entry data". §3.1 step 5's length clause later widened W8014 to 34.8–51.7% of the same sweep. Coverage recorded: the corpus and the fuzz-zip crash set were both unavailable, so the evidence is two deterministic corruption sweeps over a committed workbook and a synthetic one (`tools/fs12-probe zip-corruption`); re-run when the corpus lands, though the split does not depend on the rate |
| OPEN-8 | open | — | Whether an explicitly passed `--use-system-fonts` under `RENDLIO_SANDBOX=1` is a W8112 usage error or a silently ignored no-op. Item 2 hard-disables the capability but, unlike items 1 and 3, names no W-code for the flag that asks for it; the deny-list currently refuses it, fail-closed | Ask the three hosts that drive the sandboxed CLI programmatically (playground worker, and the two design partners embedding it in upload paths) which they can act on: an exit-3 refusal tells the host its command line is wrong, a no-op converts with fonts the caller did not ask for and reports nothing. If the answer is no-op, item 2 needs the word "ignored" and W8112's `When` column needs to exclude it; if it is refusal, item 2 gains the `→ W8112, exit 3` that items 1 and 3 already carry |
| OPEN-9 | open | — | Promotion (§10.2) that fails part way through a multi-document output set: no file system renames several files atomically, so pages 1–2 can land and page 3 fail. Currently the already-promoted paths are deleted again — a half-promoted set is itself a partial output, and FS-10 §4's exit-4 row promises deletion — leaving the destination as the run found it, minus whatever the overwrite already destroyed. Bytes already handed to a caller's destination stream (§10.5) cannot be recalled | Count real promotion failures across the corpus and the CI matrix (cross-volume outputs, read-only destinations, Windows file locks); decide whether the rollback should also restore the overwritten previous output (which needs a second temp copy per document, i.e. 2× destination space) or whether "deleted, and the report says why" is the contract |
| OPEN-10 | open | — | Whether a refused rename or delete (§10.2, and the deletes of items 1 and 3) needs more than the bounded retry it now gets. Three sub-questions: **(a)** the schedule — 4 retries, 10 ms doubling to 80 ms — is a guess, not a measurement; **(b)** a destination that stays locked currently ends the run as an internal error at exit 5, with an opaque `UnauthorizedAccessException` as the only diagnostic, where a `destination locked` W-code (W8115 is free) would let the report name the condition and FS-10 §4 give it an exit row; **(c)** the budget is per operation, so §10.3's cleanup of N held temp files can spend N × 150 ms against §8 item 4's ten-second grace, which argues for one run-scoped budget instead. The read-only-destination and directory-in-the-way cases are permanent yet indistinguishable from a lock in managed code, so they pay the budget before failing | Instrument the CI matrix and the corpus runs to log every refused rename and delete with its exception type, its attempt count and whether a retry rescued it; on Windows, run the suite with and without Defender real-time protection to size the actual lock window, and re-run the flake that produced this row (`PartialOutputScopeTests.Committing_overwrites_an_existing_output`, full-solution concurrency). If retries rescue nearly all of them, keep the schedule and drop (b); if a measurable share survive the budget, add W8115 with its exit row and pre-flight the read-only and directory cases so a permanent refusal fails immediately instead of paying 150 ms. Decide (c) from the largest N the corpus actually produces (PNG page sets) |
| OPEN-11 | open | — | A host cancellation (§9) that reaches a thread stuck inside a native call has no backstop. §8 item 4 gives the *deadline* one — grace period, temp-file deletion, exit 4 — and §9 names none, so a run cancelled 10 seconds into a 300-second deadline can hang for the remaining 290 before the deadline's own backstop reaches it, and a second Ctrl-C does nothing because §9 names no escalation either. The backstop is currently armed on the deadline alone, which is what §8 item 4 says and no more | Measure how long the P/Invoke boundaries of FS-11 §5 and the Skia/HarfBuzz calls of FS-06 actually hold a thread without observing the token; if any of them can outlast a grace period, decide between (a) arming the same 10-second grace from the cancellation rather than from the deadline — which makes W8111 a process-termination path too — and (b) an explicit escalation on a second interrupt. Ask the playground worker and the two CLI-embedding design partners which they can act on: (a) is invisible to them, (b) needs documenting as a way to lose the report |
| OPEN-12 | measured | container-guard front | Should W8004 keep its exit-4 refusal, given that a false-positive-free cap can only sit in [786, 1026] and is therefore evadable at roughly 4% amplification cost (§3.1 item 4)? | Three candidates: (a) keep it as the early exit it now is; (b) demote it to a warning and let the absolute caps own T2, the way W8106 already warns rather than aborts; (c) retire the row and the `RENDLIO_MAX_COMPRESSION_RATIO` override with it. Decide with the FS-13 corpus in hand: count parts whose ratio lands in [500, 1032] and how many are hostile, then measure the peak memory a maximal bomb reaches under (b) before W8013 fires. All three change a published exit code or override, so the outcome needs a human decision recorded in `docs/adr/`. Fixtures already exist: `LegitimateWorkbooks` in `tests/Rendlio.Ooxml.Tests` holds the twelve legal-extreme parts. |
| OPEN-13 | measured | governor front | Should §7 item 2's forced collection be compacting? Measured, a compacting Gen2 over live data **raises** the working set by ~86 MiB and committed bytes by ~85 MiB before it re-samples, so near a tight cap the mitigation can be what pushes a run over it; measured `FragmentedBytes` never exceeded 1 MiB, so compaction is not addressing the pressure that is there | Re-run `tools/fs12-probe memory` with a non-compacting Gen2 and with garbage present as well as absent; if non-compacting reclaims the same bytes without the transient, change §7 item 2 and the governor's `ForceCompactingCollection`. The shipped behaviour until then is the compacting collection §7 item 2 states |
| OPEN-14 | measured | FS-00 owner, then FS-01/FS-12 steward | Should the walk verify the CRC-32 of an entry's *produced* bytes, and does that rule belong to FS-12 (defence) or FS-01 (parse fidelity)? §3.1 step 6 compares the two headers' CRC fields to each other and nothing checks the data's content. Step 5's length clause has since caught every short or long part, leaving only damage that lands on the declared length exactly: 14.2–31.1% of single-byte damage in a committed workbook, 13.6–49.4% confined to a deflate stream, and none at all for a 512-byte burst. So this row is now purely about content | Decide the owning module with the FS-00 owner first, since a damaged file is a fidelity outcome and not an attack; then weigh one CRC-32 pass per part against URS-REP-01 ("every non-faithful outcome reported") |
| OPEN-15 | open | container-guard front | What should the run-wide `RENDLIO_MAX_UNCOMPRESSED_TOTAL` cap (W8003) be exercised against, now that §3.1's "on demand" rule is normative? `SEC-total-bomb`'s seventeen 128 MiB media parts reach the cap only under a rig that reads every ZIP entry: at M1 the part graph inflates the workbook, its worksheets, the shared strings, the styles, the theme and — since FS-03 §14 landed — the drawings, and media are `Recorded` with their bytes untouched (FS-01 §2.1), so no arrangement of relationships gets a package past 2 GB. Restructuring the fixture as seventeen 128 MiB *worksheets* does not fix it either — the walk parses each part it finishes, so the first would be refused as malformed XML long before the counter mattered, which is the "right refusal for the wrong reason" the fixture's own generator warns about. The guard itself is live and unit-tested; what is missing is a package-level fixture for it | Two candidates. **(a)** Wait for M1S: once drawings and media are decoded, media parts are inflated by the pipeline and today's fixture becomes reachable unchanged — cheapest, and the reason this row is `open` rather than a defect. **Half of (a) has now landed and it does not move this row**: FS-03 §14 took `drawing` to `Streamed`, so a drawing part's bytes do go through the run-wide counter — but `SEC-total-bomb`'s seventeen parts are *media*, and media are still `Recorded`. The remaining half is the whole of what this row waits on. **(b)** Build a fixture of four ~512 MiB worksheet parts whose content is valid, streamable SpreadsheetML (repeated `<row>` elements, so a part that is read in full parses instead of failing), which reaches the cap inside the fourth; measure the wall-clock first, because three 512 MiB XML parses may put it past what a unit-test suite can carry, in which case it belongs to `tests/Rendlio.Harness` rather than here. Decide (a) vs (b) when M1S has a date; until then §Fixtures records the divergence and `SecFixtureTests` pins the exit-0 conversion the pipeline composition actually produces, so the gap cannot go quiet |
| OPEN-16 | open | FS-12 owner | Whether 10,000 is the right default for `RENDLIO_MAX_PAGES` (§5). It is twenty times URS-NFR-01's 500-page target: a first cut chosen to refuse T17 by more than three orders of magnitude while admitting any document the 300 s timeout could finish. But the parse-time caps admit legitimate sheets that paginate past it — a one-column sheet of a million rows is about 23,000 pages at 15 pt rows on Letter — so a batch-archiving user with such a file meets W8113 and has to raise the variable. **Narrowed by RE-1146, and that is now the whole of the false-positive class.** There used to be a second and much commoner one, which was not a tuning question at all: an ordinary template declaring a whole-column `_xlnm.Print_Area` paginated over all 1,048,576 rows because FS-03 §4.1 trimmed nothing, so a 46-row workbook reached 29,960 pages and met this cap — a refusal the *engine* caused rather than the file. FS-03 **OPEN-48** ended it by meeting the unstated axis with FS-01 §3's used range. What is left for this row to decide is the genuinely large used range: a sheet whose own cells paginate past 10,000 | Measure the page counts of the FS-13 corpus's largest workbooks through the convert path once the layout stage is wired into it, and the memory the layout stage holds per blank and per content page; set the default from the largest legitimate count with headroom, and record whether FS-03 §5.3's fit-to-page search should count against the same budget |
| OPEN-17 | open | FS-12 owner, with the FS-03 owner | Whether 10,000,000 is the right default for `RENDLIO_MAX_GRID_ENTRIES` (§5), and whether the grid should carry the rows `zeroHeight` hides at all. The number is a first cut: ten times what one full-height print area costs (1,048,577 entries), so a `zeroHeight` workbook with a handful of whole-column areas converts and T18's union is refused by two orders of magnitude; and a fifth of `RENDLIO_MAX_CELLS`, so a workbook that reaches it by used-range trimming alone is already carrying ten million cells. But the parse-time caps admit legitimate workbooks that pass it — ten sheets of a million half-point rows each are ten million cells, under 8,000 pages and 10,485,770 entries — and such a file meets W8114 and has to raise the variable. The structural alternative is a sparse grid that does not materialise the rows FS-03 §3.1's `zeroHeight` bullet hides: it would shrink the constant, not remove the bound — §6.3's axis walk is still one step per row, and FS-03 §13's `SheetGrid` sketch is one record per row — so it is not taken here | Measure the grid entries the FS-13 corpus's largest workbooks spend through the convert path once the layout stage is wired into it, with and without explicit print areas, and the wall-clock and memory the layout stage holds per million entries; set the default from the largest legitimate count with headroom. Decide with the FS-03 owner whether §3.1 and §13 admit a sparse row representation, and if they do, re-measure T18's cost under it before moving the row either way |
