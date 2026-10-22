# FS-16 §13 fixture `play-turnstile-invalid`

## What FS-16 §13 says

> | Bad token (mocked siteverify) | 403 `turnstile_failed`; no blob written |

Quoted verbatim from the FS-16 §13 table (private to the ops repo). The two columns are
"what it exercises" and "key assertions".

## How this suite drives it

Cloudflare's siteverify endpoint is stubbed at the TRANSPORT, not at the port: `StubSiteVerifyHandler`
is the primary handler of the verifier's named `HttpClient`, so the shipped `TurnstileVerifier` — its
form encoding, its endpoint, its reading of `success`, its fail-closed arms — is what runs above it.
Replacing `ITurnstileVerifier` instead would leave all of that exercised by nothing, and those are
where the claims live that fail silently when they are wrong.

The row asserts 403 and `turnstile_failed`; that the mocked endpoint was actually consulted (without
which it would pass just as well against a ladder that had no step 5 at all); and that this stack's
queue is empty afterwards.

The refusal's discretion — that the body names neither the token nor the secret nor Cloudflare's
error code — is `ConversionFixtureTests.Play_turnstile_invalid_the_refusal_says_nothing_about_the_token`,
which needs no storage and is left where it is.

## Where

`../../UploadRefusalRows.cs` — `PlayTurnstileInvalidTests`, carrying
`[Trait("Fixture", "play-turnstile-invalid")]` and `[Trait("Suite", "integration")]`.
