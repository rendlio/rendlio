# ADR-002: Cached values first; recalculation only via external permissive engines

**Status:** accepted · 2026-10-01 · Deciders: steering group (pending signature) · Source: URS ENG-40..42 (settled by three research rounds)

## Context
Excel-compatible calculation is a decade-scale product in itself. Programmatically generated workbooks often lack cached values, so recalculation demand is real — but building an engine is the classic scope-death of this category.

## Decision
Default mode renders **cached values only** and reports missing/stale caches (FS-11). If ≥2 qualified buyers demand recalculation, run the 10-day sub-gate testing **Formualizer** (primary) and **IronCalc** (fallback) — both MIT/Apache Rust — behind the `IRecalcEngine` adapter. Ship only `strict-v1`: all-or-nothing closure evaluation against a published function profile; refuse rather than mix fresh and stale values. We never write our own engine — a permanent commitment per the URS NEVER list. HyperFormula excluded (GPL).

## Consequences
Bounded scope; honest behavior on cache-less files; recalc capability priced as an adapter, not a moonshot.
