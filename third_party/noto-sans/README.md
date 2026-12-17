# Noto Sans, as Gumption ships it

Gumption's own fonts (D16): the starter's designs and the test pattern are set in them, and
any design may name them, so a label prints in the same letters on every computer whatever
fonts Windows has there. The build copies them to `fonts\` beside `Gumption.exe`.

| File | What |
|---|---|
| `NotoSans-Regular.ttf`, `NotoSans-Bold.ttf` | Noto Sans 2.015, the **unhinted** TrueType files, unmodified |
| `OFL.txt` | their licence, the SIL Open Font License 1.1, as the release ships it |

From the release `NotoSans-v2.015` of <https://github.com/notofonts/latin-greek-cyrillic>,
published 2024-11-20: `NotoSans-v2.015.zip`, 117,491,253 bytes, SHA-256
`0c34df072a3fa7efbb7cbf34950e1f971a4447cffe365d3a359e2d4089b958f5` as downloaded on
2026-12-16, its files `NotoSans/unhinted/ttf/NotoSans-Regular.ttf` and `-Bold.ttf`, and
`OFL.txt`. The licence reserves no font name.

**Why the unhinted files.** The release has three builds of each face with the same outlines:
`unhinted`, `hinted` (the same 3,884 glyphs with ttfautohint's programs added) and `full`
(4,515 glyphs, hinted). Gumption measures the lowercase o from the outline. WPF runs a font's
hinting program even as Gumption draws, in ideal mode and aliased: drawn at 203, 300 and 600
dpi from 6 to 11 pt, 5 to 22% of the black dots differed between the hinted and unhinted
files (2026-12-16). The unhinted files leave nothing between the outline measured and the
dots drawn. In that test neither build drew the o shorter at the legal floor (13, 19 and 38
dots), at the one position tried. The extra glyphs of `full` are none a food label needs.

**Never edit them here.** The OFL lets them ship with any software as they are; a changed
file is a modified version under its terms. Gumption also refuses a file in its `fonts\` whose
SHA-256 is not the one `GumptionFonts` in `src/Gumption.Typography` names, so a face it
measured is the face it prints. To move to another release: replace the files, put their
hashes in `GumptionFonts`, and change the version here and in `THIRD-PARTY-NOTICES.txt`. A
test fails until all three agree.
