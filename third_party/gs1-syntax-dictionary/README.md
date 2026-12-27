# GS1's syntax dictionary, as Gumption ships it

Every application identifier GS1 has assigned, the number that says what the characters after
it in a barcode are: how many, of which kind, with which checks, and which go together. A
GS1-128 or a GS1 DataMatrix is held to it (D35).

| File | What |
|---|---|
| `gs1-syntax-dictionary.txt` | the list, unmodified, 224 entries. The build puts it inside `Gumption.Core.dll` |
| `LICENSE` | its licence, the Apache License 2.0, as the release has it |

From the release `2026-01-27` of <https://github.com/gs1/gs1-syntax-dictionary>, taken from
that tag on 2026-12-25: 30,280 bytes, SHA-256
`6461ece7c03420fb27a3f18163ef9a08694aa4bb2491dea25f63bcdf22451a99` with its LF line ends. The
file itself says how to read it.

**Never edit it here.** To move to another release: replace both files, and change the release
and the hash here and the release in `THIRD-PARTY-NOTICES.txt`, which a test holds to the file.
The count of identifiers in `Gs1BarcodeTests` will differ; read what changed before changing it.
