<p>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/mark/gumption-reversed.svg">
    <img src="assets/mark/gumption.svg" alt="Gumption's mark: a label lifting at its corner, with a g on it" width="96" height="96">
  </picture>
</p>

# Gumption

[![CI](https://github.com/TylerVigario/gumption/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/TylerVigario/gumption/actions/workflows/ci.yml?query=branch%3Amain)
[![Latest release](https://img.shields.io/github/v/release/TylerVigario/gumption)](https://github.com/TylerVigario/gumption/releases/latest)
[![Licence: AGPL-3.0-or-later](https://img.shields.io/badge/licence-AGPL--3.0--or--later-blue)](LICENSE)
![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%7C%2011-blue)

**Free label software for any label printer.** Pick a product on a touchscreen, enter a
quantity, print — with the legal type size checked on exactly what prints. Designs,
label sizes, printers, data and branding are all configuration; nothing about a
particular business is in the program. Licensed **AGPL-3.0-or-later** (`LICENSE`).

*Gumption* — label gum, and the good sense to refuse a label below the legal type size
rather than shrink it.

![The station screen: the starter's four made-up products listed with their prices, Trail
Mix picked, its 4 x 6 label previewed as it will print, a quantity keypad and a Print
button](docs/images/station.png)

## What it does

- **Prints at the counter.** Pick a product, see its label as it will print, enter a
  quantity, print. Built for touchscreens, at any size from 800 x 552, either way up.
- **Holds the label to the law.** US food labels set their required statements at no less
  than 1/16 inch on the lowercase "o" (21 CFR 101.2(c)). Gumption measures that in each
  font, fits text from there up, and refuses a label rather than shrink it. It composes
  the net quantity statement under 21 CFR 101.7, and draws a Nutrition Facts panel from
  finished figures at 21 CFR 101.9's type sizes or larger.
- **Any printer**: SATO SBPL, Zebra ZPL, EPL2, TSC TSPL, GoDEX EZPL, Datamax/Honeywell
  DPL, or any printer's Windows driver.
- **Any design and label size**, made on its Design screen with a live preview, at the
  station or at a desk, with text, barcodes, images, boxes and lines.
- **Your product list**, from a CSV, an Excel workbook or a database, with rules for values
  a register keeps inside a name. It prints from its own copy when the list cannot be read.
- **A preflight** of every product against its design, before anyone is at the counter.
- **Several stores, one set of designs**, shared through a file share, a web server, S3,
  WebDAV, SFTP or FTP.
- **Installs and updates itself**, for one account without admin rights or for the whole
  computer.

![The Design screen: the starter's designs and their elements on the left, the 4 x 6
product label drawn for a made-up product in the middle with its net weight line selected,
and that element's position, size and text on the right](docs/images/design.png)

## Status

Gumption runs end to end. Outside its tests:

- **It has printed** on one label printer, a SATO CL4NX Plus through Gumption's own SBPL,
  at a store's station on Windows 10 LTSC 1809, and on an office printer through its
  Windows driver.
- **It has installed and updated itself** on Windows 11, and an installed 0.3.0 updated
  itself to 0.4.0 from GitHub Releases.
- **Not yet tried:**
  - ZPL, EPL, TSPL, EZPL and DPL on a printer;
  - a Nutrition Facts panel on any printer;
  - the MSI installed, or the installer and updater on Windows 10;
  - a shared site followed from two computers;
  - a database other than SQL Server LocalDB, or a workbook while Excel has it open;
  - a screen reader other than Narrator, or any by someone who relies on it; a contrast theme
    or a larger text size set in Windows; display scaling above 100%; and the Design screen
    used with a finger.
- **Not settled:** on stock die-cut in two parts per label, one test pattern started at
  the gap inside a label. Print the test pattern first on such stock.

[What is not proven](docs/not-proven.md) has each of these: what was tried, how and when.

## Install

Gumption is for Windows 10 or 11. From the
[latest release](https://github.com/TylerVigario/gumption/releases/latest), run
`Gumption-win-Setup.exe`: it installs Gumption for your Windows account, with no admin
rights. [Installing and updating](docs/installing.md) says how to install it for every
account on a computer or run it from a folder, how it updates itself, and how to check
that a release's files are the ones its source builds.

## Starting out

[`config/`](config) is the starter: one station, a 4 x 6 product label, a 4 x 6 back
label with a Nutrition Facts panel, a 2 x 1 shelf tag, and four made-up products to try
them with, three of them with made-up panels. Gumption opens on it into its
**guided setup** (D15), which asks whether the computer prints labels or designs them, and
then what only a business can answer: its product list, who packed the food, and its
printer. To try Gumption first, choose the made-up sample
products, type any packer line, and choose **Pictures** for the printer to save labels as
pictures.

Installed, Gumption ships the starter beside `Gumption.exe` as `starter\` and never
edits it there. Its licence ships beside it too, as `LICENSE.txt`, with
`THIRD-PARTY-NOTICES.txt` and a `notices\` folder for the parts it is built on. The first run copies it to **`C:\ProgramData\Gumption\`**, the machine's
**site**: its configuration, stations, designs, product lists and pictures. The Design screen
saves there, so updating Gumption, which replaces its program folder whole, loses
nothing (D7, D11). Every Windows account on the computer may change what is
there, so whichever account runs Gumption first does not lock the others out. To make it
yours:

1. **Answer the guided setup**: the station, its product list and which of its columns
   holds what, what its labels say of your business, and the printer. It opens by itself
   until the station is ready, and again from **Set up this station...** in the
   station's **☰ Menu**; **Stations**, in the same menu, changes any station after.
2. **Make your designs and label sizes** on the **Design** screen: **Design** in the
   station's menu, or a computer of its own: answer **Design labels** when its setup asks
   what it is for.
3. **Set `branding`** to put your business's name and logo on the station. A logo
   Gumption cannot read, or an accent that is not a colour, is warned of and left out.
4. **Run the preflight** and read what it says about every product before printing.

A site can live anywhere, such as on a file share, and several computers can follow one:
[Sites and stations](docs/sites-and-stations.md) says how.

## Documentation

- [Installing and updating](docs/installing.md): Setup, the MSI and the portable zip;
  how Gumption updates itself, and from where; and how to check a release.
- [Sites and stations](docs/sites-and-stations.md): what the site, a station and each
  computer keep; where a site lives; following a shared site; the Stations screen, and
  what a station's file holds.
- [Designs and label sizes](docs/designs.md): stocks and designs, the Design screen, and
  how the legal type size binds what prints.
- [Product data](docs/product-data.md): the product list from a file, an Excel workbook or a
  database, rules and item values, the net quantity statement, facts, and printing from a
  copy.
- [At the station](docs/station.md): printers, the guided setup, the menu, Settings,
  About, Gumption's log, and touch and display sizes.
- [What is not proven](docs/not-proven.md): what has run outside the tests, where and
  when, and what has not.
- [Building and the source](docs/building.md): the commands that build, run, check and
  package Gumption, and what each project is.
- [`docs/decisions.md`](docs/decisions.md): what has been settled, why, and what was
  ruled out. US rules only, and Windows only, both for now. The facts live in their
  own program, Larder, whose file a station prints from. Printable documents are made with
  [press](third_party/press/README.md), vendored at a release. One program at a desk
  and at the station; a site kept outside the program; a shared site delivered whole,
  each screen publishing what was changed on it; a version from its release tag;
  installed with Velopack, and updating itself; a release made by a workflow with an
  App, published, signed for, and built again byte for byte; and stations kept as files
  Gumption writes, edited on its Stations screen.
- [`docs/data-model.md`](docs/data-model.md): the proposed data model, with products,
  items and packages, imported snapshots, and the law as versioned rule packs. The
  Nutrition Facts panel does not wait for it: Gumption draws a finished panel, which
  Larder or the site makes, and the model says what Larder would make it from.

## Building from source

Open `Gumption.slnx` in Visual Studio 2026, or:

```
dotnet build
dotnet test --solution Gumption.slnx
dotnet run --project src/Gumption.Station     # Gumption, on a copy of the starter in out\site\
```

[Building and the source](docs/building.md) has the rest: the Design screen alone, the
preflight, test printing, and packaging a release.

## Contributing

How to set up, test a change and shape a pull request is in
[`.github/CONTRIBUTING.md`](.github/CONTRIBUTING.md), and the conventions every change
keeps are in [`CLAUDE.md`](CLAUDE.md). Report a vulnerability privately, as
[`.github/SECURITY.md`](.github/SECURITY.md) says, not in an issue.
