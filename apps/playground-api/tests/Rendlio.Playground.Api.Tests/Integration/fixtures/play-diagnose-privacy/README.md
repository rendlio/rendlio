# FS-16 §13 fixture `play-diagnose-privacy`

## What FS-16 §13 says

> | POST /v1/diagnose happy path | `done` carries `reportUrl` only — no `resultUrl`, no `thumbnails`, no out.pdf blob exists; report is structure-only (ENG-12) |

Quoted verbatim from the FS-16 §13 table (private to the ops repo). The two columns are
"what it exercises" and "key assertions".

## How this suite drives it

A privacy claim with two halves that fail independently: a body that carried a result URL would
hand a caller a document, and a blob that existed would mean one was produced whether or not anybody
was told. Both are asserted, against a real container.

The body half also checks the GRANT list, which is the same claim one layer down: a route that
omitted the field but still minted the URL would have handed the document to whoever read the log.

The storage half checks that `results/{jobId}/out.pdf` and `results/{jobId}/thumb-1.png` do not
exist, and that `report.json` DOES — the row is "reportUrl only", not "nothing at all".

"Structure-only (ENG-12)" is a property of the report the ENGINE writes, and the CLI seam is what
carries the request for it. What this composition can state is that the run really took the
`diagnose` verb rather than a convert that happened to skip its upload — which is the failure that
would leave every other assertion here green. So the report's own `mode` is read back, and its page
count is checked to be zero, because FS-10 §3 says diagnose never writes a document and so paginates
nothing.

## Where

`../../SurfaceRows.cs` — `PlayDiagnosePrivacyTests`, carrying
`[Trait("Fixture", "play-diagnose-privacy")]` and `[Trait("Suite", "integration")]`.
