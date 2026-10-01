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
