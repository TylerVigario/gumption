# Larder's snapshot, the format Gumption reads

Larder keeps what a food business knows of its foods, and makes each store one file of finished
labels. Gumption prints from that file (D84). This is the format the two have between them, as
Larder gives it. Nothing here is in the program: it is for whoever works on the reader, and
`example.json` is what the tests read.

| File | What |
|---|---|
| `FORMAT.md` | Larder's description of the format, without what it says of two commands of its own |
| `schema.json` | its JSON Schema, unmodified |
| `example.json` | its example, unmodified: a made-up store that has every part and every state |

The format is `larder.snapshot/1`, as it stood on 2027-01-01. SHA-256, with LF line ends:

| File | SHA-256 |
|---|---|
| `schema.json` | `90ef7606ba448b45243b1604c13d4404caacce106a5b9b236365dd853351570c` |
| `example.json` | `d872995d4fc3e91eb7df68fcdaaead55f8c11b0ba6f93dc2c4b5db01ba458315` |

Larder's author is Gumption's, and gives these files here under Gumption's license, the
AGPL-3.0-or-later.

**Never edit them here.** When the format changes, replace all three, change the date and the
hashes, and read what changed before changing what reads it: `LarderFile` and `LarderPanel` in
`src/Gumption.Core/Data/`, `LarderLabel`, `StatementPlace`, `PackageContents` and
`PackageSizes` in `src/Gumption.Core/Fields/`, and `PanelWords` in `src/Gumption.Core/Nutrition/`.
