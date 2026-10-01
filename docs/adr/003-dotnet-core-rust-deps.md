# ADR-003: .NET core; Rust only as pre-built dependencies; pre-registered flip criteria

**Status:** accepted · 2026-10-01 · Deciders: steering group (pending signature) · Source: URS ENG-60

## Context
The team is strongest in .NET/C#; the best recalc engines and some parsers are Rust; WASM/small-binary futures favor Rust; team velocity favors .NET.

## Decision
The engine core is **.NET** (alpha now; NativeAOT + C ABI at build phase). Rust components are consumed only as pre-built native libraries behind FFI (recalc engines at M4; Silurus parsers only if the M1 spike shows ≥30% effort saving). The layout IR, compat-report schema, and harness are language-neutral and frozen at M1 so a future core swap never invalidates the moat (fixtures, corpus, scoreboard).

## Flip-to-Rust criteria (scored at G3, never argued mid-build)
All three required: (a) users demand WASM/small-binary; (b) the spike shows fidelity parity on the corpus slice; (c) ≥3 engine volunteers commit to Rust at 30h/week.

## Consequences
Maximum team velocity now; the expensive assets are language-independent; the language question has a date and a rubric instead of a permanent argument.
