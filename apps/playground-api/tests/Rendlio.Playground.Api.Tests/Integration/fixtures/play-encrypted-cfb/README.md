# FS-16 §13 fixture `play-encrypted-cfb`

## What FS-16 §13 says

> | Password-protected xlsx (CFB wrapper) | 422 `encrypted_file`; nothing enqueued or stored |

Quoted verbatim from the FS-16 §13 table (private to the ops repo). The two columns are
"what it exercises" and "key assertions".

## How this suite drives it

A file whose first eight bytes are the CFB header Excel wraps an encrypted workbook in, under a
genuine `.xlsx` name — which is what a password-protected workbook actually looks like, and the whole
reason FS-16 §3.1 step 7 exists separately from step 6.

`ConversionFixtureTests` already drives this ladder over an in-memory store and can therefore count
what it holds. What this row adds is the same ladder over the account the service really writes to,
where "nothing stored" is a statement about a container shared with every other Azurite-backed class
in the assembly. So the claim is made where it is exact: this stack's OWN queue is empty afterwards,
and the refusal carried no job identifier — which is the only thing a blob path is composed from. The
accepted-upload row beside it is the control: it shows what a request that IS stored does to the same
two places.

## Where

`../../UploadRefusalRows.cs` — `PlayEncryptedCfbTests`, carrying
`[Trait("Fixture", "play-encrypted-cfb")]` and `[Trait("Suite", "integration")]`.
