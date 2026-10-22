# FS-16 §13 fixture `play-renamed-zip`

## What FS-16 §13 says

> | `.docx` bytes renamed `.xlsx` | passes magic check (ZIP) but engine exits 3 → status `failed/invalid_input` |

Quoted verbatim from the FS-16 §13 table (private to the ops repo). The two columns are
"what it exercises" and "key assertions".

## How this suite drives it

A real word-processing package — `word/document.xml`, no `xl/workbook.xml` — under an `.xlsx`
name, composed in `StubCliBinary.RenamedWordPackage()`.

The row is about the SEAM between two checks that look alike and are not. FS-16 §3.1 step 7 reads four
bytes and is satisfied; the engine opens the container and is not. Only an end-to-end row can state
that, because either half on its own is consistent with the other having refused. So this one asserts
the 202 first, then `failed/invalid_input`, then that the failed body carries neither a `resultUrl`
nor a `reportUrl` (§3.2: "present only when done"), and that no document was written for a job that
failed.

The same input is CONFORMANCE.md row T6 at the CLI seam, against the same fixture property, so this
row and that one move together at swap day.

## Where

`../../EngineOutcomeRows.cs` — `PlayRenamedZipTests`, carrying
`[Trait("Fixture", "play-renamed-zip")]` and `[Trait("Suite", "integration")]`.
