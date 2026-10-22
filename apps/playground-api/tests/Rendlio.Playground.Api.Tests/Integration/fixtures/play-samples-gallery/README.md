# FS-16 §13 fixture `play-samples-gallery`

## What FS-16 §13 says

> | GET /v1/samples, incl. with `PLAY_ENABLED=false` | static JSON served in both cases; sample URLs resolve; no Turnstile required |

Quoted verbatim from the FS-16 §13 table (private to the ops repo). The two columns are
"what it exercises" and "key assertions".

## How this suite drives it

The gallery is what the site island falls back TO when the playground is off, so "served in both
cases" is the whole row: a kill switch that took the gallery down with the uploader would leave the
site with nothing to show on exactly the day it needs something. The row therefore boots the service
twice and compares the two documents rather than merely checking both answered 200.

"Sample URLs resolve" is asserted as a property of the DOCUMENT and not of a network: the island puts
these straight into an `<a href>`, so a relative or malformed one is a dead link on the marketing
site rather than a failed request anyone would see in a log. Every `pdfUrl` and `thumbnailUrl` must
parse as an absolute `https` URI.

"No Turnstile required" is asserted at the stubbed siteverify endpoint: a GET of the gallery carries
no token and must not cause a verification request.

## Where

`../../SurfaceRows.cs` — `PlaySamplesGalleryTests`, carrying
`[Trait("Fixture", "play-samples-gallery")]` and `[Trait("Suite", "integration")]`.
