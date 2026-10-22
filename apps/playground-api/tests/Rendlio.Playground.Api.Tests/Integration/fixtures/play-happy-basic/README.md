# FS-16 §13 fixture `play-happy-basic`

## What FS-16 §13 says

> | Full happy path with a 3-page workbook | 202 → done; out.pdf written; report ungated fetch OK; SAS expiry ≈ 1h |

Quoted verbatim from the FS-16 §13 table (private to the ops repo). The two columns are
"what it exercises" and "key assertions".

## How this suite drives it

A three-sheet workbook composed in `StubCliBinary.ThreeSheetWorkbook()` — three sheets because
the CLI under test paginates one page per sheet, so the row's "3-page" is what the engine produces
rather than a number this suite asserts into existence.

The row runs the whole pipeline: a real `multipart/form-data` POST to `/v1/conversions`, the blob the
ladder writes to `uploads/{jobId}/in.xlsx`, the message it puts on this stack's own `conversions`
queue, the FS-16 §4 consumer, the CLI as a child process, the artefacts step 6 uploads to `results/`,
and the §3.2 status route polled until it answers `done`.

Four assertions, one per clause of the row:

* **202 → done** — the POST is accepted and `GET /v1/conversions/{jobId}` reaches `done`.
* **out.pdf written** — the document in `results/` is a PDF, and `report.json` beside it is a
  convert report.
* **report ungated fetch OK** — the `done` body carries a `reportUrl`, the grant behind it names the
  `results` container and the report blob and nothing wider, and the report itself is readable and is
  schema v1. What is NOT asserted is a signature Azure accepts: the lane's emulator implements
  `getUserDelegationKey` only in OAuth mode, so a real signature is the staging leg's (B2-18/B2-20).
* **SAS expiry ≈ 1h** — as an equality against the API's stopped clock, not a tolerance. The hour is a
  contract with the caller and a few seconds of slop would pass just as happily on fifty-nine minutes.

## Where

`../../HappyPathRows.cs` — `PlayHappyBasicTests`, carrying
`[Trait("Fixture", "play-happy-basic")]` and `[Trait("Suite", "integration")]`.
