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
| `schema.json` | `2f7e5aae0abd06bbb60c7e2f00cf7bdd44c7497b8f11a1472e0e9a6dcc79ea73` |
| `example.json` | `9857b93f3a75e08b551ed9100622f23beab4e44714f17a40f8b3b9ef1304d4f6` |

Larder's author is Gumption's, and gives these files here under Gumption's license, the
AGPL-3.0-or-later.

**Never edit them here.** When the format changes, replace all three, change the date and the
hashes, and read what changed before changing what reads it: `LarderFile` and `LarderPanel` in
`src/Gumption.Core/Data/`, `LarderLabel`, `StatementPlace` and `PackageContents` in
`src/Gumption.Core/Fields/`, and `PanelWords` in `src/Gumption.Core/Nutrition/`.
