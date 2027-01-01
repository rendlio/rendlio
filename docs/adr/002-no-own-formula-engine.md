# ADR-002: Cached values first; recalculation only via external permissive engines

**Status:** accepted · 2026-10-01 · Deciders: steering group (pending signature) · Source: URS ENG-40..42 (settled by three research rounds)

## Context
Excel-compatible calculation is a decade-scale product in itself. Programmatically generated workbooks often lack cached values, so recalculation demand is real — but building an engine is the classic scope-death of this category.

## Decision
Default mode renders **cached values only** and reports missing/stale caches (FS-11). If ≥2 qualified buyers demand recalculation, run the 10-day sub-gate testing **Formualizer** (primary) and **IronCalc** (fallback) — both MIT/Apache Rust — behind the `IRecalcEngine` adapter. Ship only `strict-v1`: all-or-nothing closure evaluation against a published function profile; refuse rather than mix fresh and stale values. We never write our own engine — a permanent commitment per the URS NEVER list. HyperFormula excluded (GPL).

## Consequences
Bounded scope; honest behavior on cache-less files; recalc capability priced as an adapter, not a moonshot.

## Amendment 2026-11-27 — the trigger is replaced, and the adapter arrives in a formatting-evaluation scope first

The "≥2 qualified buyers" trigger above is **replaced by an operator instruction** (RE-1153, 2026-11-27). What forced it is a fidelity gap rather than a demand signal: the acceptance report on the Vertex42 Simple Gantt template records **9 `expression` conditional-formatting rules** and a workbook-scoped defined name `today = TODAY()`, none of which can be rendered from cached values — a `cfRule` carries a formula and no cached result, so the whole visual language of that template (weekend shading, the today line, the bars) is refused at M1 while every cell value on the page is already correct. The ADR-compliant remedy is not a bounded in-house expression evaluator: a parser plus an evaluator for that grammar **is** the engine this ADR forbids, at whatever scope it is scoped, and that reading stands. The remedy is to bring the `IRecalcEngine` adapter forward in a narrower scope — **formatting evaluation** (FS-11 §2.7): CF expressions, computed `cellIs` operands, formula cfvo, x14 rule content and the defined names they reference, evaluated per rule against the workbook's own Excel-saved **cached values**, with cell values never recalculated. `strict-v1` recalculation (§3) follows as phase 2 of the same adapter and the same shim, unchanged in substance. Which engine is chosen is **not decided here** — that is the engine-choice ADR the phase-1b child (RE-1175) writes on the spike's measurements, and it is the document that names Formualizer or IronCalc. **We never write our own engine** — restated unchanged, and unchanged by this amendment: everything the formatting scope evaluates is parsed and computed by the external engine, and Rendlio code still only tokenises formula text for detection (FS-11 §1 constraint 1).

## Amendment 2026-12-30: a workbook without results is calculated

The default mode no longer prints an empty cell for a formula that was saved without a result (RE-1918). Such a workbook, which is what programs write, is **calculated through the adapter: all of its formulas or none**, against a published list of functions (FS-11 §3). A workbook with results prints them, as before. `strict-v1` calculates every workbook and writes no document when it cannot.

What stays is the core of this decision: results of two origins are never mixed, a workbook that cannot be calculated as Excel does it is refused by name, and we write no engine. The engine is Formualizer for the cells too (ADR-019). The ten-day protocol is replaced by the measurement FS-11 §7 states: 55,416 formulas of 175 workbooks, cell against cell with Excel.
