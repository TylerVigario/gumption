# Gumption's mark

A die-cut label, its bottom-right corner lifting to show the gum side, with a g on it
(D13 in [`docs/decisions.md`](../../docs/decisions.md)). It is Gumption's own, like its
name. A site's `branding` puts that site's name and logo on its station; it does not
replace this.

| File | What |
|---|---|
| `gumption.svg` | the mark, drawn on a 64-unit grid; from 48 px up |
| `gumption-32.svg`, `gumption-24.svg`, `gumption-16.svg` | the mark drawn again for 32, 24 and 16 px, each on its own pixel grid, so that the label's edges and the g's stem fall on whole pixels. Scaled down instead, the mark blurs at every edge |
| `gumption-reversed.svg` | for a dark background: a white label and an ink g |
| `gumption-mono.svg` | in black alone, as a label printer prints: the corner outlined instead of amber |
| `gumption.ico` | Gumption's icon, on `Gumption.exe`, every window and Setup: every size Windows asks for, 16, 20, 24, 32, 40, 48, 64 and 256 px, each drawn from the SVG made for it. `tools/mark/icon.ps1` makes it; it is committed, and made again only when the mark changes |

**Colours.** The label is the station's ink, `#1B1F24` (`Ink` in `App.xaml`), with an
edge of `#4A5562` just inside it, so that a dark taskbar or header cannot swallow the
label. The corner is amber, `#F2B441`: label gum. The g is white.

**Changing the mark.** Change every SVG the change touches, run `tools/mark/icon.ps1`,
and look at the sizes it made: Windows' own icon reader will extract one, as
`[System.Drawing.Icon]::new('assets\mark\gumption.ico', 16, 16).ToBitmap()`, and
WPF's `IconBitmapDecoder` reads them all. `MarkTests` holds the icon to every size, and
`Gumption.exe` to carrying this icon rather than an older one.
