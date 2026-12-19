<p>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/mark/gumption-reversed.svg">
    <img src="assets/mark/gumption.svg" alt="Gumption's mark: a label lifting at its corner, with a g on it" width="96" height="96">
  </picture>
</p>

# Gumption

**Free label software for any label printer.** Pick a product on a touchscreen, enter a
quantity, print — with the legal type size checked on exactly what prints. Designs,
label sizes, printers, data and branding are all configuration; nothing about a
particular business is in the program. Licensed **AGPL-3.0-or-later** (`LICENSE`).

*Gumption* — label gum, and the good sense to refuse a label below the legal type size
rather than shrink it.

**Status, 2026-12-08:** Gumption runs end to end, as one program (D6). At the station:
product pick → preview → quantity → print, a preflight of every product, a print log, a
touch settings screen, and any printer — its own language (SBPL, ZPL, EPL, TSPL, EZPL, DPL) or its
Windows driver. Its **Design** screen, behind the settings PIN at the station or alone
at a desk, makes label sizes and designs with a live preview rendered as a station
prints, and test-prints a design before it is saved. **A SATO label printer has printed
through Gumption's own SBPL, and an office printer through its Windows driver; ZPL, EPL,
TSPL, EZPL and DPL are unrun** — see *What is not proven*.

Open `Gumption.slnx` in Visual Studio 2026, or:

```
dotnet build                                              # whole solution
dotnet test --solution Gumption.slnx                      # Microsoft.Testing.Platform
dotnet run --project src/Gumption.Station                 # Gumption at the counter, on a copy of the starter in out\site\
dotnet run --project src/Gumption.Station -- --config <path> --station <id>
dotnet run --project src/Gumption.Station -- --design     # the Design screen alone, as at a desk
dotnet run --project src/Gumption.Station -- --design --config config\gumption.jsonc   # change the starter itself
dotnet run --project tools/Gumption.Preflight -- --render --products config/sample/products.csv   # the starter's designs with the made-up sample: CSV report + PNGs in out/
dotnet run --project tools/Gumption.Preflight -- --config <path> --template <id>
dotnet run --project tools/Gumption.Preflight -- --printers   # this machine's printers and routes
dotnet run --project tools/Gumption.Preflight -- --print-to "<queue>" --test-pattern
dotnet run --project tools/Gumption.Preflight -- --export-rule out/fit-rule.json   # the fit rule as data
dotnet publish src/Gumption.Station -p:PublishProfile=station-win-x86   # self-contained, out/publish/
dotnet tool restore                                       # vpk, Velopack's packager, at .config/dotnet-tools.json's version
dotnet vpk pack -u Gumption -v <version> -p out/publish/win-x86 -e Gumption.exe -r win-x86 --msi --instLocation PerMachine -o out/velopack
```

`<version>` is the build's, as MinVer gives it (D10), so the installed Gumption and its
updater agree on which is newer.

## Starting out

[`config/`](config) is the starter: one station, a 4 x 6 product label and a 2 x 1
shelf tag, and four made-up products to try them with. Gumption opens on it into its
**guided setup** (D15), which asks what only a business can answer: its product list,
who packed the food, and its printer. To try Gumption first, choose the made-up sample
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
   station's menu, or `Gumption.exe --design` at a desk.
3. **Set `branding`** to put your business's name and logo on the station. A logo
   Gumption cannot read, or an accent that is not a colour, is warned of and left out.
4. **Run the preflight** and read what it says about every product before printing.

A site can live anywhere; `--config` points Gumption and the preflight at its
`gumption.jsonc`. Without `--config`, Gumption uses the first of:
1. its copy of the **shared site** this computer follows, if it follows one;
2. `config\gumption.jsonc` in the working folder or one above it, as a site folder
   keeps it. In Gumption's own source tree, where that is the starter that ships, it is a
   copy in `out\site\` instead, made the first time, so trying Gumption there, its setup
   included, never changes the starter. Delete `out\site\` to start again from the
   starter; pass `--config config\gumption.jsonc` to change the starter itself;
3. `C:\ProgramData\Gumption\gumption.jsonc`, made from the starter the first time.

It never uses a configuration inside its own folder, and the Design screen will not
save there. Keeping a business's site **outside** this repository is the intended
arrangement.

## Installing and updating

A release comes three ways (D11):

- **`Gumption-win-Setup.exe`** installs Gumption for the Windows account that runs it, in
  `%LocalAppData%\Gumption`, with no admin rights, with shortcuts on the desktop and in
  the Start menu.
- **`Gumption-win.msi`** installs it for every account on the computer, in Program Files.
  It needs an administrator, by hand or by Group Policy, and so does every update after.
  Its dialogs are the WiX Toolset's, under their own licence, which may ship beside
  Gumption's (D11).
- **`Gumption-win-Portable.zip`** runs from wherever it is unpacked.

Releases are not code-signed yet, so Windows' SmartScreen warns about a downloaded
installer until someone chooses to run it anyway.

An installed Gumption looks for a newer version when the station starts, and again each
day while it runs. When it finds one, the station screen's status bar says so, and
labels print as usual. Tapping that opens **About**, which anyone may open, under the
build it would replace; there **Install ... and restart** asks for the settings PIN,
downloads it, closes Gumption, and opens the new version on the same site and settings.
Nothing installs until someone asks, and never in the middle of a print. **Look now**
looks again. The Design screen alone, at a desk, does not look, and the Design screen's
About offers no update, since installing closes it over designs not yet saved.

The site's `gumption.jsonc` says whether and where, under `updates`:

- `check` (true): false never looks, and contacts nothing;
- `checkHours` (24): how often a running station looks again, from 1 to 168. A look
  that fails is tried again in an hour;
- `source` (null): Gumption's own releases, at the repository About names. Instead:
  - a GitHub repository's address reads that repository's releases, leaving out those
    marked as prereleases;
  - a web address, or a folder's full path such as `\\server\share\gumption`, reads
    releases as `vpk pack` writes them, for a site that tries a version before its
    stations take it;
- `allowUnencrypted` (false): an `http://` source is refused without it. Releases are
  not code-signed, so the connection is all that vouches for what installs.

Looking sends the source the computer's architecture, its Windows, Gumption's package
name and the installed version.

### Check a release

A release on GitHub carries two proofs, each signed through GitHub (D12): that its files
are the ones it published, and that Gumption's release workflow built them, from main.
With the [GitHub CLI](https://cli.github.com), in the folder the files were downloaded
to (for release 0.1.0, say):

```sh
gh release verify-asset v0.1.0 Gumption-win-Setup.exe --repo TylerVigario/gumption
```

checks that the file is the one release 0.1.0 published. A pass ends with
`✓ Verification succeeded! Gumption-win-Setup.exe is present in release v0.1.0`.
`gh release verify v0.1.0 --repo TylerVigario/gumption` checks the release as a whole,
and lists each of its files with its SHA-256.

```sh
gh attestation verify Gumption-win-Setup.exe --repo TylerVigario/gumption \
  --signer-workflow TylerVigario/gumption/.github/workflows/release.yml \
  --source-ref refs/heads/main --format json \
  --jq '.[].verificationResult.signature.certificate | [.buildSignerURI, .sourceRepositoryRef] | @tsv'
```

checks where the file came from. Any workflow in the repository, run from any branch,
can have GitHub sign a statement about a file, so the command names the workflow that
makes releases and the branch it runs from, and fails on any other. A pass exits 0 and
prints them:

```
https://github.com/TylerVigario/gumption/.github/workflows/release.yml@refs/heads/main	refs/heads/main
```

Without `--format`, the command prints nothing at all when its output is not a terminal,
which looks the same as a check that never ran. The statement is also a file on the
release, `Gumption-<version>.sigstore.json`; given with `--bundle`, it is checked instead
of GitHub's copy, and with `--custom-trusted-root` and a root fetched beforehand by
`gh attestation trusted-root`, with no network.

A release's files can also be built again from its tag, and come out byte for byte as
published: on Windows, with PowerShell 7 and exactly the .NET SDK `global.json` names,

```sh
git clone https://github.com/TylerVigario/gumption
cd gumption
git checkout v0.1.0
pwsh tools/release/build.ps1 -Version 0.1.0 -Out out/rebuild
```

which prints each file's SHA-256, to compare with the ones `gh release verify` lists.

A release up to 0.1.0 stops building once an advisory has been published against a package
it holds, because its builds treated a known vulnerability as an error; later ones only warn
(`tools/audit/README.md` says why). To rebuild one of those, set `NuGetAudit=false` in the
environment first. The digests it prints say whether its files still match.

## A site, its stations, and each computer

What Gumption is told is kept at three levels, each changed in one place:

- **The site** is what the whole business shares: `gumption.jsonc`, written by hand once
  (the branding, the shared PIN, the default station, updates, and how a shared site is
  kept), the designs and label sizes, and the stations.
- **A station** is a place where labels are printed, such as one store's counter: its
  name, its default design, where its products come from and which column holds what,
  which design each kind of product gets, and values such as the packer line. It is a file in the site (D14), written by
  **Stations** and the guided setup (D15). Every computer that is
  that station reads the same list in the same way, so two stores can share designs and
  print their own products and prices.
- **Each computer** keeps its own: which station it is, its printer and how labels sit
  in it, its PIN, the shared site it follows, and the password of its station's database
  user, encrypted so that only it can read it. They are in its `settings.json`, which no
  other computer has: written by **Settings**, and the password by the product list
  panel, where the rest of the list is set.

A shop with one computer has all three on it; they part once a second computer, or a
second store, prints the same designs.

## Several stations, one site

Computers that should print the same designs **follow a shared site** (D8). One place
holds it, and each computer prints from its own checked copy, so it keeps printing when
the network does not work. Set it on **Settings → Sharing**; the screens call a site a
*setup* (D8). A station that cannot load anything offers the same screen beside its
errors.

| Location | Example | Notes |
|---|---|---|
| a folder | `\\server\labels\site`, `G:\labels\site` | a file share, a mapped drive, or a folder a sync client keeps |
| a web address or CDN | `https://labels.example.com/site/` | read only; publish to the server or bucket behind it, set as **Publish → Somewhere else** |
| WebDAV | `davs://cloud.example.com/remote.php/dav/files/labels/site` | Nextcloud, IIS, Apache, many NAS boxes |
| S3 | `s3://bucket/site` | Amazon S3, or any S3-compatible service with its address set (Cloudflare R2, Backblaze B2, MinIO). The user name is the access key. S3 refuses a computer whose clock is more than 15 minutes out; Gumption says so, and by how much |
| SFTP | `sftp://files.example.com/labels/site` | a password or a private key file; the server's host key must be trusted |
| FTP | `ftp://files.example.com/site` (TLS required), `ftps://…` (implicit TLS) | plain FTP only with **Allow unencrypted** |

To start one, set the location on one computer and press **Publish this computer's
designs there**. Then set every computer to follow it. One whose station the site does
not have, such as a computer set up as the starter's station, stops once it follows it
and says so, until its station is chosen in **Settings → Station**. From then on:
- **The Design screen edits a working copy, and Save publishes it** to every computer
  that follows the site. Each one checks between prints every
  `siteCopy.checkMinutes` (10), and the computer that saved changes at once.
- **If someone published after this copy was made**, Save asks whether to publish
  over theirs or keep theirs and discard the changes made here.
- **If the location cannot be reached**, the change stays saved on this computer,
  unpublished. Every computer, this one too, prints the last published designs until a
  Save publishes it.
- **Each computer says on screen who published what it prints**, and since when it has
  not been able to check. It warns after `siteCopy.warnAfterHours` (24) and stops
  printing after `siteCopy.refuseAfterDays` (7); either can be turned off.
- **The print log's `site` column** names the snapshot each label came from.

**Security.**
- Passwords are stored encrypted for the computer, never in plain text.
- An unencrypted location is refused unless allowed.
- A server whose key Windows does not trust, and every SFTP server, is accepted only by
  the key set as trusted. **Try it** shows the key a server presents, to check with
  whoever runs it before trusting it.
- A snapshot is checked file by file before a station uses it.

## Designs and label sizes

Nothing about a label is in code. Two kinds of file, one per item, under a
configuration's `designs/` folder:

- **`stocks/<id>.json`** — a label stock: width, height, the pre-printed artwork used
  for previews (never printed), notes. A new label size is a new stock.
- **`templates/<id>.json`** — a design: which stock it is printed on, and its elements.
  Elements are **text** (fixed size or auto-fit, wrap, align, rotate, conditional),
  **regulated text** (fitted from the legal floor up, refused rather than shrunk),
  **barcodes** (Code 39, Code 128, UPC-A, EAN-13, QR, Data Matrix — whole-dot modules),
  **images** (PNG, JPEG, BMP, GIF or TIFF), and **boxes and lines**. Fields come from
  the product, the station and the date: `{name}`, `{price:0.00}`, `{netQuantity:upper lb-oz grams}`, `{ingredients}`, `{packDate:yyjjj}`,
  `{station.packedBy}`, and any column of the data. A number takes a .NET number format,
  and a whole number also pads: `{plu:D5}`.

A mistake in a design is refused, never thrown: a font with no lowercase "o" to
measure, an image Gumption cannot read, a format that cannot write the product's value.
The element says why, and the label does not print, as with any element refused; the
rest of the screen goes on working, and the checks name what they can as the design loads.

The **Design** screen writes these files; they can also be written by hand. Every length
carries its unit (`"85diu"`, `"0.885in"`, `"8pt"`, `"2mm"`) and keeps it on save; a
bare number is refused, because 8 pt and 8 DIU differ by a third. What is not a design
is a station's ([Stations](#stations)), including its printer's **calibration per
stock**, since different stocks sit differently in one printer, or the site's, in
`gumption.jsonc`. Resolution and print width are per printer. The one thing no file can
do is set regulated text below the 1/16" floor.

## Stations

Each station is a file of its own in the site, `stations/<id>.json` (D14); the
starter's is `stations/station.json`, which names no product list and no packer line
until its guided setup has them (D15). **Stations**, in the station's menu behind the
same PIN as Settings, edits each of them, listed beside the one shown, whichever
computer it is opened on; at a desk, the Design screen's **Stations...** button opens
it, beside *Preview for station*. Save writes the station as the Design screen writes a
design, publishing it to a shared site. Opened from the Design screen, it edits that
screen's working copy, and what is left unsaved there is saved with the designs.

The station picked is shown in five sections, chosen above its page (D18): **Station**,
its name and how each other section stands; **List**, its product list; **Rules**, which
rows it reads and how; **Review**, its products as the rules read them; and **Labels**,
what its labels print. Each section, and each station in the list, says its problems and
its unsaved changes in words, such as *Rules, 1 problem, changed*; a bar under the
sections opens one with a problem. Moving between them asks nothing and loses nothing,
and Ctrl+Tab goes to the next. Save saves them all; it refuses a station with an error
the configuration could not load, and saves one that only lacks what its guided setup
asks, saying so. On a window narrower than 760, the station list is a page of its own.
Stations sets:

- the station's **name**;
- the **design** a product prints with when it names none;
- its **product list**: a file, the encoding it is saved in and what separates its
  values, or a database; **which
  column holds what**, one row for each field the site's designs read, offering the
  list's columns; **Test**, which reads it; and the first products as it reads. A file
  in the site's folder goes with the site; one named by a full path elsewhere, such as
  where a register saves its export, is read by each computer at the station there;
- **which design each product gets**: the list's column that says which kind each product
  is, such as a department, and for each of its values a design, or the station's own.
  Each value the list's products carry is a row, with how many carry it, and so is each
  the station gives a design though no product carries it now, so it can be taken away.
  A column of more than 40 different values, such as the item number, is not one of kinds
  of product, and its rows are not offered. With no column chosen, one headed `template`
  is read, as every field's own name is. Staff can still choose another design at the
  counter;
- which of the list's **rows** it reads, the **weight rule** and the **item values**
  ([Rules and item values](#rules-and-item-values));
- the **values** the designs name as `{station.…}`, such as the packer line.

The product list is set in one panel, the same on Stations and in the guided setup's
products step, so whichever a station is set up with, it asks the same questions and
says the same of what it read. It holds what this computer keeps of the list too: the
**database password**, for this computer's own station, which Save keeps in this
computer's settings and never in the station's file. A computer whose Settings once
named a product file of its own, which earlier versions offered, still reads it; the
panel says so, with **Use the station's list** to stop.

It makes a **new** station, **copies** one, and **deletes** one. A deletion warns that
every computer that chose the station stops until its Settings picks another. A site
keeps at least one station, and its default station, `defaultStation` in
`gumption.jsonc`, until that file names another.

Gumption writes a station as it writes a design: plain JSON holding only what differs
from the defaults, so a comment added by hand is lost on the next save, and a value
written by hand that equals the default is left out. The rest of the station is written
in the file by hand. Paths in it are relative to the site, not to the `stations` folder.
It holds:

- `id`: fixed once the station is made. Each computer's settings name the station by
  it, its offline copies of the items and the facts are kept under it, and the print log
  records it.
- `name`: the station screen's title, after the business's name, and what Settings →
  Station and the Design screen call it.
- `template`: the design a product uses when it does not name one. `templateCodes` maps
  a product's `template` field to a design, per station, because the same code can
  mean different designs at two stores; the list's column it is read from is
  `products.columns.template`. Stations sets both, as *which design each product gets*.
- `printer`: how the station prints until a computer's **Settings** saves a printer for
  it; from then that computer uses its own, every printer setting of it
  ([Any printer](#any-printer-set-up-on-the-station)). Until a printer, or pictures of the
  labels, is chosen, the station is not ready and its setup asks (D15); pictures are saved
  in `outputFolder`.
- `products`: the product list's `path`, its `encoding` (`"utf-8"` unless set, or
  e.g. `"windows-1252"`), its `delimiter` (`"comma"` unless set, or `"tab"`,
  `"semicolon"` or `"pipe"`), its `columns`, `include` and `exclude` filters, `rules`,
  their `cases` and `itemValues` ([Rules and item values](#rules-and-item-values)), its
  `facts` join and `offline` copy ([Product data](#product-data)).
- `values`: fixed text a design names as `{station.<key>}`, such as `packedBy`, the
  packer line food labels carry (21 CFR 101.5): who packed it, and where. A line whose
  values are all empty hides itself, so a station that leaves empty a value a design
  prints in a regulated line is warned of it in the checks, the preflight reports each
  of its labels for review, and the station is not ready until its setup has it (D15).
- `printLog`: the CSV every print is added to; leave it out for none.

`gumption.jsonc` keeps what the whole site shares, set once: its branding, the
Settings PIN, the default station, how a station treats its copy of a shared site,
updates, and where the designs are. A station written in its `stations`, as every
station was before D14, still loads. The first Save that changes it moves it to its
own file, and takes its entry, with the comments inside it and directly above it, out of
`gumption.jsonc`. That is the one change Gumption makes to `gumption.jsonc`: the rest
stays byte for byte as it was written, and the change is read back before it is written,
or not made. An id in both places is an error, naming both. A station's problems name
its file, as `stations/station.json $.printer.dpi`.

## Product data

A station reads its products through two adapters: an **item source** (codes, names,
prices) and a **facts source** (statements, and which product each code is). The items
come from a file, CSV or text separated by tabs, semicolons or pipes, or from a
database; the facts from CSV. **Larder**, the facts server,
is next ([`docs/data-model.md`](docs/data-model.md#sources-and-snapshots)).

The item list's `columns` maps the fields a design uses to the list's columns; `"a|b"` takes the first that is not empty. An `include`
filter (column → regular expression) leaves out rows the counter should never see, and an
`exclude` filter of the same shape leaves out the rows it matches: a row is read when it
matches every `include` and no `exclude`. Stations sets both, choosing from the values each
column has in the list, which it writes as a pattern matching exactly them, such as
`^(?:Bagged|Gifts)$`; a column of more than 40 values takes a pattern typed.

A site's patterns, here and in the facts' `include` and `expect`, run on every station
that follows the site, so each runs in time proportional to the value it is matched
against (.NET's `NonBacktracking`), whoever published it. The default engine backtracks:
`^(a+)+$` took 2.8 s to fail on 26 characters, and more than five minutes on 41 (.NET 10,
measured). So what needs backtracking is refused when the configuration loads, naming
what in the pattern: a lookahead or lookbehind, a backreference, an atomic group, a
conditional, or a pattern too big to build, such as `(a{0,1000}){1000}`. To leave rows
out, match what to keep. A match that passes a second is a failed read naming the pattern,
not a station held.

### Rules and item values

Some lists hold a value inside another: a register whose names end in the weight, `Raw
Almonds 28oz`, with no weight column, and names cut off at the register's length. A
station's `rules` work such values out after its `columns`, in the order written, as data:
Gumption runs no site's script (D17). Each rule has a `step`, the field it reads `from`, an
optional `tag` to name it by, and, if it is for some products only, a `where` (column →
pattern, as `include`):

| `step` | What it does |
|---|---|
| `quantity` | reads a weight at the end of `from`, in the `units` it names, into `fixedWeight` in ounces (or `into`), or a count into `count`; `rest` names the field that takes what is left, such as `name`, and `cutAt` the most characters the source keeps |
| `extract` | the named groups of a `pattern` matched against `from`, into fields of those names |
| `replace` | each match of a `pattern` in `from` replaced `with` a text |
| `trim` | the spaces off the ends of `from` |
| `lookup` | `from`'s value looked up in a `table`, `into` a field |

`quantity` reads `oz`, `lb` and `lbs` as the rule names them, and `#` for pounds only
where a rule names it, since the abbreviations the labeling rules list do not include it
(D17). `1.5lb` is 24 oz. Where the rule names a count's word, `ct`, `cnt`, `count`, `pc`
or `pcs`, it reads a count, a whole number of pieces, into `count`:
`Peppermint Sticks 6Ct` is 6 (D19). `pk` and `pack` are not counts but packs, each unit
with its own quantity. A weight or a count may be run into the word before it, as a
register short of room writes `Pistachios14oz`, but not into an x, which may be a pack
(`x8oz`). It refuses what it could only guess at: a pack or a fraction (`2/8oz`,
`2 x 8oz`, `1 1/2 lb`), two weights (`1 lb 8 oz`), a weight and a count where it reads
counts (`8 oz 4 ct`), a number with a comma, a volume (`12 fl oz`), a unit the rule does
not name, a weight of 0, a count that is not a whole number of pieces, a name with no
weight or count at its end, and a name as long as `cutAt` whose end does not read as one,
which it says may have been cut off. A weight or a count read from a name as long as
`cutAt`, or run into the word before it, prints, and is listed to check.

A rule that cannot give a value **holds its product**: it is not printed, and the station
says which rule and why, until the item values give the value. A rule may keep what was
there instead (`"onFailure": "keep"`), but not one that writes a statement the law
requires (`fixedWeight`, `count`, `uom`, `ingredients`, `allergens` or `warnings`): that
is a load error.

`cases` are examples the rules must agree with, run each time the configuration loads:

```jsonc
"rules": [
  { "step": "quantity", "tag": "weight-from-name", "from": "name", "rest": "name",
    "units": ["oz", "lb"], "cutAt": 30, "where": { "dept": "^(?:Bagged)$" } }
],
"cases": [
  { "given": { "name": "Raw Almonds 28oz", "dept": "Bagged" },
    "expect": { "name": "Raw Almonds", "fixedWeight": "28" } },
  { "given": { "name": "Gummy Worms 2/8oz", "dept": "Bagged" }, "refused": true }
]
```

One the rules read otherwise is a load error saying how, so a shared site whose rules
were changed to read one wrongly is not installed at any station that follows it (D8).

`itemValues` names a CSV of values given item by item, in the site's folder so a shared
site carries it: a column `itemNumber`, and one for each field it gives, such as
`fixedWeight` in ounces, `count` and `countAlone` (D19), or `name`. Each station reads
only the file it names, and one item number can be a different product at another store,
so give each station a file of its own unless the stores' numbers mean the same products.
A value the file gives takes the place of the list's and of a rule's, for what the list
lacks or gets wrong: the weight or count of a product whose name has none, or the whole of
a name cut short. Where it gives a statement the law requires that a rule read
differently, the product is held until one of them is corrected. A file that is missing is
warned of when the configuration loads.

Stations sets the filters, the weight rule and the item values, and shows every product of
the station's list as they read it: the held first, then those to check, each with the
name as the list has it and why. Other rules are written in the station's file, and
listed there.

A site's patterns, here and in the facts' `include` and `expect`, run on every station
that follows the site, so each runs in time proportional to the value it is matched
against (.NET's `NonBacktracking`), whoever published it. The default engine backtracks:
`^(a+)+$` took 2.8 s to fail on 26 characters, and more than five minutes on 41 (.NET 10,
measured). So what needs backtracking is refused when the configuration loads, naming
what in the pattern: a lookahead or lookbehind, a backreference, an atomic group, a
conditional, or a pattern too big to build, such as `(a{0,1000}){1000}`. To leave rows
out, match what to keep. A match that passes a second is a failed read naming the pattern,
not a station held.

**From a database.** A station whose `products` has `"kind": "odbc"` reads its item list
from a database, such as a register's back office, through ODBC and the driver the
database's maker provides, installed on the station. Stations, or the guided setup, sets
it up: choose *A database* under *Products come from*, give the connection and the query,
and press **Test**, which reads the list away from the screen and says how many items
came back, with which columns, and what is not right. The screen reads a station's
database once, when it first shows the station, and then only on Test or Reload: never
on an edit, since one that does not answer would hold the screen until its timeout. Its
preview and column choices show what was read. Its `odbc` section has:
- **`connection`**, the ODBC connection string: a data source set up on the station
  (`DSN=Register`), or a driver and its settings
  (`Driver={ODBC Driver 18 for SQL Server};Server=BACKOFFICE;Database=Register;Trusted_Connection=Yes`).
  It may not hold a password: the configuration is plain text, and a shared site copies
  it to every station. Connect with Windows sign-in, or through a data source set up on
  the station, or as a database user named here (`UID=reader`) whose password each
  station computer keeps: entered in the product list panel, in its guided setup or on
  Stations, and stored encrypted for that computer, as a shared site's
  password is. The password is added to the
  connection only to connect, and is never written to a station's file or named in the
  log. A password the computer cannot decrypt, as in a settings file copied from another,
  is a database it cannot read: the station prints from its copy and says to enter it
  again.
- **`query`**, one `SELECT` returning a row for each item. Its columns are the list's,
  mapped by `columns`, filtered and worked out by its rules as a file's are; name a worked-out one
  with `AS`. The configuration refuses a query that is not one statement that reads:
  connect as a database user that can only read all the same, since a check of the text
  is not a lock.
- **`timeoutSeconds`**, from 1 to 600, default 15: how long connecting, and then the
  query, may take. A station starting or reloading with the database down waits that
  long, then prints from its copy.

Values are written as the database holds them: a `money` price of 8.49 is `8.4900`,
which a design's price format prints as `8.49`. A file a computer's Settings named in an
earlier version is read in place of its database.

A station that cannot read its list, with no copy to print from, is not ready. Its
guided setup, from the menu, says why on its products step, where the list is put right:
the file's path, or this computer's database password. **Test the product list** reads
the list as the panel stands, before it is saved, with the password as typed. Test reads
this computer's own station with this computer's password; a login that fails without
one is said to be tested on one of the station's own computers.

A list file's values are separated by commas unless `products.delimiter` names
`"tab"`, `"semicolon"` or `"pipe"`, for an export that separates them with one of those.
A quoted value may hold the separator, as in a CSV. The separator is never guessed from the file: one
whose header reads as one column holding another separator was read with the wrong one,
and says which it looks to have; like any list that is not whole, it does not replace
the station's copy. The facts table and its keys file are CSV.

A file is read as UTF-8 unless its source's `encoding` names another: `products.encoding`
for the item list, `products.facts.encoding` for the facts table and keys file. Many
registers export `"windows-1252"`. A byte-order mark in the file overrides the setting.
Bytes that are not text in the encoding are never guessed at. The data's problems name
their lines, and an element that would print one is refused.

`fixedWeightGrams` is computed from `fixedWeight` in ounces, rounded down so the label
never overstates the contents; FDA's rule allows a metric statement (21 CFR 101.7(p)), and
the packaging law asks for one except on foods packaged at the retail store level (15
U.S.C. 1453(a)(2), (a)(6)), so whether grams print is the design's, for the packages it is
used on.

**Net quantity.** The form is the design's; the law is Gumption's. A design prints the
statement with a token that names its form, e.g. `{netQuantity:upper lb-oz grams}`, and
Gumption composes it from the product's `fixedWeight` in ounces and its `count` under 21
CFR 101.7:
- "NET WT 7 OZ (198 g)" under a pound;
- from 1 lb, "NET WT 28 OZ (1 LB 12 OZ) 793 g", with the pounds in parentheses
  (101.7(j)(1));
- from 4 lb, in pounds only (101.7(k));
- with a count, "6 PIECES, NET WT 3 OZ" (101.7(a)), or the count alone, "6 PIECES", only for
  a product whose `countAlone` is `yes` (D19).

The token's words, in any order:
- `upper` ("NET WT 7 OZ") or `mixed` ("Net Wt 7 oz"): every token says one;
- `lb-oz` ("1 LB 12 OZ"), `lb-fraction` ("1 3/4 LB") or `lb-decimal` ("1.75 LB"),
  101.7(m)(1)'s three forms: needed only for a package of 1 lb or more;
- `grams` to add grams, rounded down (101.7(p) allows them; the packaging law asks for them
  except on foods packaged at the retail store level, above);
- `count` ("6 COUNT") or `pieces` ("6 PIECES"), the word a product's count prints in,
  written out, since 101.7(n) has no abbreviation for a count: `ct` is refused, saying so.
  Without one, a count prints only where it is the whole statement, which is refused;
- `count-first` ("6 PIECES, NET WT 3 OZ") or `count-last` ("NET WT 3 OZ, 6 PIECES"),
  since 101.7 fixes no order: needed only for a product with a count and a weight;
- `net-contents` ("NET CONTENTS 6 PIECES") or `no-net` ("6 PIECES"), since "net contents"
  before a count is optional (101.7(j)(3)): needed only for a count alone.

**Nothing is assumed.** A token that does not say what a package needs is refused,
naming the options; a word Gumption does not know is a configuration error; a token
with no letters is a configuration warning. A new design on the Design screen starts
with a bare `{netQuantity}`, so it asks for its form.

Five checks keep the statement honest:
- **A design whose weight line prints ounces only** (`{fixedWeight}` in a
  `weightFormats` entry) **is refused** for a package of 1 lb or more, rather than
  printed short.
- **A weight 101.7(d) does not let the label state as given is refused**: one in more
  than two decimal places, which Gumption does not round, since rounding up overstates
  the contents and which way to round is the labeler's; and a pounds form that would need
  more places, or a fraction finer than thirty-seconds, e.g. `lb-decimal` for 17 oz
  (1.0625 lb). The refusal names the forms that do state it.
- **A product with no weight or count** is reported, because a weight line with nothing
  to say hides itself, and 101.7(a) requires the statement.
- **A design that prints no net quantity** for a product with a weight or a count is
  reported, for the same reason: one with no `{netQuantity}` for a count, or whose line
  shows only `when` there is a `{fixedWeight}`.
- **A count alone is refused** unless the product's `countAlone` is `yes`. It states the
  quantity only where it gives adequate information (101.7(c)), and a solid food's is in
  weight (101.7(a)); which products' counts are enough is the labeler's to judge, one by
  one, so nothing is assumed.

Packages weighed at packing are not composed yet: they wait for a scale's reading at the
station.

Statements kept in their own table — ingredients, allergens, warnings, one row per
product or per version of one — join in through `facts`:

- **`table`** — the facts table; only rows whose `statusColumn` (default `status`) is
  `currentStatus` (default `current`) are used.
- **`keys`** — optional, columns `site,code,product`: which product each store's item
  code is, for stores that share a table. `site` names this station's store;
  **`fallbackSite`** lends another store's keys for codes this one does not list, and
  flags every product matched that way.
- Or the item list carries the product id itself (`productColumn`, default `product`,
  matched by exact header).
- **`include`** drops facts rows; **`expect`** keeps them and flags the product when a
  column does not match — for a table that also holds rows meant for other uses.

Facts columns are fields as `facts.<column>`. Every gap — no mapping, no current row,
a fallback used, a statement that came from the item list instead — is a line in the
preflight report, not a silent blank.

**Offline.** The station keeps a copy of every read of its item list and of its facts.
When either cannot be read, for example because a share, a service or the register's
computer is down, it prints from the copy and shows the copy's age on its status line.
It does the same when what it reads is not whole: empty, cut short inside a quoted
field, a record with the wrong number of fields, a doubled column, or a column the
station reads missing, as when a file is caught half-written or an export renames its
price column. That read does not replace a whole copy, and the data's problems say what
is wrong with it. A copy is used only for the list or table it was read from. The age
counts from the last time the source was read, whether the station prints from the copy
or from what it read. A running station reads both again every few minutes, and loads
again when either changed, went away or came back, so it prints a price change without
a restart, and a station left running is held as one restarted would be. **`offline`**
in a station's `products` sets how often to read (`checkMinutes`, default 10), when to
warn (`warnAfterHours`, default 24) and when to hold every label (`refuseAfterDays`,
default 7, or `null` never to hold), for both copies. Where the copies are kept is
`folder`, beside the machine's settings by default. The details, and what is not done
yet, are in [`docs/data-model.md`](docs/data-model.md#sources-and-snapshots).

## Any printer, set up on the station

**Printers.** Whatever the make, what is sent is the label as rendered and checked —
a bitmap — so the legal-size check is of exactly what prints. Two settings decide how:

- **Language** — SATO **SBPL**, Zebra **ZPL** (and its many emulators), Zebra/Eltron
  **EPL2**, TSC **TSPL**, GoDEX **EZPL**, Datamax/Honeywell **DPL**; or *detect*, read
  from the queue's driver name. EZPL and DPL carry a label at most 2040 dots wide (a
  row's length is one byte): 10" at 203 dpi, but 3.4" at 600 dpi, so a wider stock is
  warned of as the station loads and prints through the driver. Each encoder names the
  vendor manual it was built from, and what is unconfirmed.
- **How to print** — *automatic* (print where the printer is installed, write
  pictures where it is not, so one configuration serves the station and a desk), the
  printer's **raw queue**, a **network printer** on port 9100, the printer's own
  **Windows driver** (any printer at all, label printer or not), or files for testing.

**Guided setup (D15).** Until a station is ready to print its own labels, the station
screen shows what it still needs in place of its products, and the setup opens, one step
a page: where the setup comes from, which station this is (one of the site's, or a new
one named here), its product list with the first products as they read, what its labels
say of the business, its printer, a test label and a settings PIN. Each step saves as it
is left, by **Next**, **Back** or **Finish later**, the station's through the Design
screen's save and the computer's through Settings'; Next stays on a step the saved files
do not yet answer, and says why. The test label and the PIN can be left for later. A
computer following a shared setup is not asked for the products and statements, which
are the shared setup's; it is told what that setup lacks, and where it is changed.
Whether a station is ready is read from its files each time, never recorded, so a site
set up by hand never sees the setup; D15 lists what it takes.

**The menu (D15).** The **☰ Menu** button at the left of the station screen's header
opens a panel down the left of the screen, its entries a finger's size, each with a
line on what it does: **Set up this station...**, behind the settings PIN,
**Settings**, **Design**, **Reload**, **About** and **Close Gumption**, which waits for
a label being printed. Where this computer's setup comes from is changed on **Sharing**,
from the setup's first step, Settings' Sharing section, or the screen shown when the
setup cannot load, where Settings cannot open. Tapping beside
it, its own Menu button, or Esc closes it. A panel, as point-of-sale programs keep
these, rather than a menu bar, whose items are sized for a mouse pointer.

**Settings screen.** **Settings**, in the station's menu, opens this machine's
settings, sized for a finger on a touchscreen: which station this PC is,
the printer (picked from those installed, with the language and resolution
detected), how to print, language, resolution, rotation, darkness and speed, a
network printer's address on an on-screen keypad, **alignment per label stock** with
arrow buttons. The station's product list, and the database password this computer keeps
for it, are set in the guided setup and on Stations, not here. The route it will take is shown
live; **test pattern** and **test label** print with the settings as edited, before
saving. A **PIN** is optional and set on the screen itself: set or change it, turn
it off for this computer, or follow a shared `settingsPin` from the configuration. This
computer's own is stored salted and slowly hashed (PBKDF2 with SHA-256, 600,000
iterations), so the settings file does not give it away. It keeps settings from being
changed by accident; it is not security, since a few digits can all be tried by someone
who has the file. These settings are the machine's own: kept in
`C:\ProgramData\Gumption\settings.json`, apart from the site's configuration and
outside the program folder, so an update or a new design never loses them.

**About.** **About** in the station's menu, and the Design screen's **About** button,
which serves it alone at a desk, show which build this is, with, on the station's, its
updates (D11): what was last found, **Look now**, and **Install ... and restart** while
a newer version waits. They show its copyright (`Copyright` in `Directory.Build.props`), that Gumption is free
software under the AGPL with no warranty, where its source code is (`RepositoryUrl`
there, shown as text: a link at a station would open a browser over its screen), and the
licence and the third-party notices to read, from the files beside `Gumption.exe`: what
the AGPL asks a program with a screen to show (its "Appropriate Legal Notices", section
0). On screen they are a page to read, in the screen's own font, that nothing selects:
their layout for a fixed-width page (the line breaks of their wrapping, the spaces that
indent and centre) is taken out, so they wrap to any width; the files are word for word.
A screen reader reads them line by line. The menu's About is not behind the settings PIN,
as Settings is, so anyone at the counter can read them: the AGPL asks for "a convenient
and prominently visible feature".

**Gumption's log.** What Gumption did and what went wrong, errors on any thread
included, one file a day in `logs\` beside the settings file:
`C:\ProgramData\Gumption\logs\gumption-<yyyymmdd>.log`, where a site's print log usually
is too. Each day's file is kept for 90 days. Each time the station loads, every problem
its configuration has is written there in words, with where it is, so a configuration
that stops a station can be read from somewhere else. A station and a Design screen open
at once on one computer both write to it. `--Logging:LogLevel:Default=Debug` logs more. The log
is Serilog's file sink behind .NET's standard `ILogger`.

**Which build.** Each run's log starts with the build, as the bottom of the Settings
screen shows it: `Gumption 1.2.0 (commit abc1234)`. The version comes from the release
tags (D10): a commit tagged `v1.2.0` builds as 1.2.0, and the commits after it as
`1.2.1-alpha.0.<n>`. Before the first tag, builds are `0.1.0-alpha.0.<n>`. The commit is
added by the .NET SDK; a build from uncommitted changes shows the commit they were made
on. Built outside git, such as from a release's source archive, the version is the last
release the tree records, with no commit: exact from a release's own archive, and the
release a later commit follows otherwise. Build from a clone, or give the version with
`-p:MinVerVersionOverride=1.2.0`.

**Design screen.** Designs are changed where they are printed (D6). **Design** in the
station's menu, behind the same PIN as Settings, opens it on the design and product
on screen; at a desk, `Gumption.exe --design` opens it alone, and asks for the PIN too
if that machine has one. **Preview for station** draws the label for any station in the
configuration: its products, its values such as the packer line, and its printer's dpi;
**Stations...** beside it changes the stations ([Stations](#stations)).
This machine's station is drawn as it prints, with its own Settings' printer, and a
product file of its own if an earlier Gumption's Settings named one; another station's
Settings are on that computer, so its preview takes the
configuration's. **Test print** sends one label of the design as it stands, saved or
not, as this machine's station: its printer and alignment, its values, and the product
chosen for the preview, whichever station that is for. It refuses one that does not fit
at a legal size, and the print log marks it a design test print. The screen says
where Save goes: this computer's designs, or a publish to every station that follows a
shared site. Its title is marked, and Save highlighted, only while saving would change
a design's or a station's file: tapping an element or a field, or a change undone by
hand, leaves nothing unsaved. The station the screen was opened from reloads when it
closes. On a desk monitor its panels sit beside the label; below 1200 px wide they slide
over it, one at a time.

**Touch.** Gumption assumes a touchscreen: large targets, finger scrolling, on-screen
keyboards and keypads, segmented choices instead of small drop-downs, and on the Design
screen finger-sized handles at any zoom, arrows that nudge the selected element, a full
keyboard that comes up when a finger touches a field, and a label that fits itself to
the window.

**Any display (D9).** Every screen lays itself out for the window it has, from 800 x 552
DIPs (an 800x600 screen less its taskbar) up, landscape or portrait. On the station
screen the label preview grows with the screen, and on a portrait screen the preview and
the keypad sit under the products.

**Test printing from the command line.** `Preflight --printers` lists this machine's
printers and how each station would print; `Preflight --print-to "<queue>"
--test-pattern` prints the measurable test pattern (a 1" square, a ruler along the top
edge and another down the side numbered in inches, a barcode, legal-floor text) through
the route a station would use, and `--dry-run` only saves the picture. The pattern's
top ruler belongs on the label's top edge, over any pre-printed art. On pre-printed
stock a pattern that has slipped onto a blank panel can look the tidier of the two.

## How the legal type size binds the build

US food labels set their required statements at no less than **1/16 inch, measured on
the lowercase "o"**, and no letter more than three times as high as it is wide (21 CFR
101.2(c), which applies 101.7(h)(1) and (2)). Gumption reads that height from each font file,
so the floor is per face; rounds it up to whole dots at the printer's resolution;
fits a zone marked `regulated` from the floor **up**; and **refuses the label rather
than shrink it** if the text does not fit. A refusal shows in the preflight report, per
product and design, before anyone is at the counter.

The floor is then checked in the dots that will be sent. WPF runs a font's hinting as it
draws, and many hinted faces flatten the o's overshoot at small sizes, drawing it a row of
dots shorter than its outline: Arial's o at its floor at 300 dpi is 18 dots, 0.060 in. So
Gumption draws the measured letter (the o, or H for text in capitals) as the label is
drawn, at the printer's resolution and at 16 positions within a dot, and raises the floor
a fifth of a percent at a time until it covers the rows 1/16 in needs (`DrawnLetter`).
Measured on 2026-12-16 with Windows 11's fonts, the raise was up to 3.4% (Georgia), and
none for Gumption's own unhinted Noto Sans, Franklin Gothic, Verdana or Arial Bold; once a
size drew enough rows, every larger size tried did too.

Configuration cannot set a regulated `minSize` and cannot give a regulated zone a
fallback face, since a different face is a different floor. A regulated face must be the
face named, by what its font says it is (D16): the family as written, not a shorter one
WPF found by reading the last words as a style (`"Arial Bold"` is Arial's bold face
whatever weight is set); the weight and width set, as the face was designed; and drawn as
designed, not thickened or slanted to stand in for a face the computer lacks. Its file's
name is no part of it: Windows takes as Arial Bold whatever file its registry names, such
as a `Copy of arialbd.ttf` brought from another computer. A design may note the file and
version a Windows font had when it was made (`expectFile`, `expectVersion`), and a
computer that differs is warned; the face is measured as it is.

Gumption ships its own fonts, **Noto Sans** Regular and Bold, in `fonts\` beside
`Gumption.exe`. A face takes them with `"source": "gumption"`: looked up there alone, the
same file on every computer, and refused if the file has changed. The starter's designs,
the test pattern and a new text element use them, so the starter prints on any computer
whatever fonts it has. A face without a source is Windows'. A zone's minimum can be
*raised*, per zone or per product, for the net-quantity statement, whose minimum grows
with the principal display panel's area (21 CFR 101.7(i)). Where a zone takes it from a
product field (`minLetterHeightField`) and has no `minLetterHeight` of its own, a product
without the field is held to 1/16" and listed by the preflight, since 1/16" is a net
quantity's only on a panel of 5 sq in or less. The starter's 4x6 design reads
`netQuantityMinHeight`, which its sample products do not have: it is for a site to fill in.

## What is built

| Project | What |
|---|---|
| `src/Gumption.Typography` | the 21 CFR 101.2(c) type-size engine: per-face floors from the font files, refuse-don't-shrink fitting; whether a face is the one named, and Gumption's own fonts with the hash of each (D16); and the `us-fda` rule pack, the printing rules as cited data (`Rules/us-fda.json`) |
| `src/Gumption.Core` | the design model (stocks, templates, elements) with unit-explicit lengths, its validator, and the design files; the item list and facts join, through item-source and facts-source interfaces; the station's offline copies of the items and the facts; field formatting; the WPF renderer to 1-bit printer dots at any size and resolution; barcodes in whole-dot modules; the preflight report; the printer languages and routes; the print log; shared sites (D8): snapshots, the station's copy, publishing, and the folder, web, WebDAV, S3, SFTP and FTP locations |
| `src/Gumption.Station` | Gumption itself, `Gumption.exe`, one program (D6), for touch on any display from 800 x 552 DIPs (D9). The station screen: search with an on-screen keyboard, preflight status per product, design switch, preview over the stock artwork, quantity keypad, print, the guided setup that a station not yet ready opens into (D15), and the menu (D15): Set up this station, Settings, Stations, Design, Reload, About, Close Gumption. Stations, each station's name, default design, product list, columns, rules and values (D14, D17), in five sections that each say their problems (D18), from the menu or the Design screen. The Design screen: label sizes and designs; drag, resize and nudge elements; every property editable with units; live preview for any station, with its products and values, at its printer's dpi; validation as you go; a check of every product against the design; a test print. The Sharing screen. About, with Gumption's updates, which installs a newer Gumption through Velopack (D11), and the status bar's notice that one waits. Generic Host + MVVM Toolkit |
| `tools/Gumption.Preflight` | every product against its design, as a CSV report, optionally a PNG and printer job per label; `--products` checks a list in place of a station's own; printer listing and test printing; `--export-rule` writes the fit rule as JSON for other tools |
| `tools/ui` | PowerShell scripts that drive a running Gumption through UI Automation, read its screens, capture them, and audit a window's touch targets across screen sizes (D9); its README says how |
| `tools/release` | how a release is made (D12): `build.ps1` builds a release's files from a commit, the same bytes on any machine; `msi.ps1` takes out what Velopack's MSI would take from the moment; `cliff.toml` is how the release decides its version and writes `CHANGELOG.md`. `.github/workflows/release.yml` runs them |
| `tools/audit` | the vulnerability audit, CI's and the release's: every known vulnerability in the packages Gumption restores fails it until the package is updated or `set-aside.jsonc` sets the advisory aside with a reason and a date; its README says why and what to do |
| `tools/Gumption.Accessibility` | Microsoft's Axe.Windows rules, the automated checks of Accessibility Insights for Windows, run against a running Gumption's window; `tools/ui`'s README says how. A development tool: nothing of it ships |
| `assets/mark`, `tools/mark` | Gumption's mark (D13): the SVGs, and the icon `Gumption.exe` and Setup carry, which `tools/mark/icon.ps1` makes from them; its README says what each file is |
| `tests/` | the compliance guards; configuration validation; what makes a station ready to print (D15); the data join; formatting; rendering at other sizes and resolutions; every barcode symbology read back by an independent decoder; designs surviving a save byte for byte; stations as files, and the one change Gumption makes to `gumption.jsonc` taking out only the station, its comments and a comma; each printer language's byte layout; network and driver printing; publishing and following a shared site, conflicts, tampered snapshots, and each location against a stand-in server; the machine folder every account may change. `Gumption.Station.Tests` tests the station without a window: loading what another program installed, holding labels and letting them go, what the screen calls a hold, a print whose log cannot be written, the menu and a Close Gumption that waits for a print, the guided setup step by step (what Next refuses, what Back and leaving keep, a new station, a site of several stations, a computer following a shared setup), the Design screen's Keep theirs and what it counts as unsaved, Stations moving a station out of `gumption.jsonc` and publishing it, its sections saying their problems and changes, and Save refusing a station the configuration could not load, and the Design screen keeping to labels, Gumption's own log, its updates (when it looks, again while it runs, where, what the station screen says of a newer version, and that nothing installs during a print), that every tab's contents reach UI Automation, and that every field and list on the screens has a name for a screen reader |
| `tests/Gumption.Core.Tests/Fixtures/two-stores` | the made-up data the tests run on: two stores sharing a facts table, three designs. Nobody's real data |
| `config/` | the starter: a site's configuration, its station, designs, and made-up products in `sample/` that its setup offers. It ships beside `Gumption.exe` as `starter\`, and the first run copies it to `C:\ProgramData\Gumption\` (D7) |
| `LICENSE` | AGPL-3.0, the official text. It ships beside `Gumption.exe` as `LICENSE.txt` |
| `third_party/noto-sans` | Gumption's own fonts (D16): Noto Sans 2.015 Regular and Bold, unhinted and unmodified, and their licence. The build puts them in `fonts\` beside `Gumption.exe`; its README says from where, and why those files |
| `THIRD-PARTY-NOTICES.txt` | every part Gumption ships that others made (.NET, the MVVM Toolkit, Serilog, ZXing.Net, SSH.NET with Bouncy Castle, FluentFTP, Velopack, the WiX Toolset's dialogs in the MSI, and Noto Sans): what it is for, its licence and copyright, then each licence word for word. It ships beside `Gumption.exe`, with .NET's and the MVVM Toolkit's own notices in `notices\`, copied from the packages the build uses, and the notices of what Velopack's executables are built from and of WiX's parts of the MSI, which `tools/notices/velopack.ps1` makes from Velopack's source into `third_party/velopack/`. A test holds it to the packages that ship, both ways, Velopack's notices to its version, and Gumption's fonts to the files that ship and their hashes |

The tests use only fonts that ship with Windows, and Gumption's own. One — the
word-order case of the font-naming trap — needs Franklin Gothic, which comes with Office,
and skips without it.

### What is not proven

- **One label printer has printed: a SATO CL4NX Plus at 305 dpi on USB, at a store's
  label station, 2026-12-08.**
  - Gumption ran there from the x86 self-contained folder, with no install and no admin
    rights, on Windows 10 Enterprise LTSC 1809, the oldest Windows it is meant for.
  - SBPL printed with every encoder default (STX/ETX framing, hex graphic, the leftmost
    dot the highest bit, a 1 bit black, the media size sent) and rotation 180. The test
    pattern and product labels printed one label per job, readable and at scale.
  - After a few millimetres of vertical alignment on the Settings screen, a product
    label sat correctly on pre-printed stock, and its barcode scanned at the register.
- **Stock die-cut in two parts per label is not settled.** In that test, one test
  pattern started at the gap inside a label and printed on its lower part; the prints
  before and after it started at the label's top. Why is not known. The printer finds
  where a label starts from the gap, and such stock has two gaps per label. Until the
  cause is found, print the test pattern before labels on such stock, and check that
  its top ruler lands on the label's top edge.
- **A render does not repeat exactly on every machine.** On this development machine,
  two renders of one design are identical to the dot. On GitHub's Windows Server runner,
  two renders of the same design, with nothing changed between them, differed in one or
  two dots of a 915 x 1525 label, at a letter's edge (2026-12-10). Why is not known: WPF
  draws the text, with no setting of Gumption's between. A type size is fitted on the
  face's measurements, not counted in dots, so the legal floor does not depend on it, but
  a label and its preview may differ by that much. The test that a save changes nothing
  allows 16 dots for it.
- **Gumption's own fonts have not printed on a label printer, or run on Windows 10.** They
  are drawn into the label's picture as any face is, and that picture is what every route
  sends.
- **The o is counted in the dots sent, not on the label.** The floor is raised until the
  measured letter, drawn alone, covers 1/16 in of dots at 16 positions within a dot, and a
  test counts the o's rows on a whole label at 203, 300 and 305 dpi. What the printer makes
  of those dots on the stock, such as how far its ink spreads, is outside what Gumption
  checks. The hinting measured is Windows 11's; a Windows 10 station's older fonts are
  checked the same way as it runs, but none was measured here.
- **ZPL, EPL, TSPL, EZPL and DPL have not run on a printer.** Their encoders follow
  each vendor's manual; what the manuals leave open (EPL, TSPL, EZPL and DPL polarity)
  is a setting, settled by the first test pattern on each make. Every starter label
  encoded as EZPL and as DPL was rebuilt from the job's bytes and matched its picture to
  the dot. The manuals leave more open:
  - EZPL: whether a printer needs the line end after a graphic row's counted bytes, and
    whether its quantity, `^P`, applies in graphic mode, where none of the manual's
    examples uses it. The first print of a quantity shows both.
  - DPL: that the first row of the image is its top, which the first test pattern shows.
    DPL stores the label as an image in the printer's memory, and each job deletes the
    last one's. The manual reclaims a deleted file's space only by packing, which it says
    only I-Class and A-Class printers do, so whether a long day of labels fills the
    memory of the others is not known. The **Windows-driver route has printed for
  real**: the test pattern and a label on an office laser printer, 2026-11-09,
  confirmed by the Windows print log.
- **The Design screen has not been used by a designer, or by a finger.** UI automation
  drove it at 1024x768 and at a desk's size: the panels, the on-screen keyboard, a test
  print of an unsaved change, the PIN, saving, and the station reloading and printing
  the saved design. Dragging an element with a finger is untested: it relies on the
  label's scroll view handing a touch on an element to the element instead of panning.
- **Screen sizes are measured at 100% scaling only (D9).** On 2026-12-09, UI automation
  measured the station screen, with and without its keyboard, at eleven sizes from
  800 x 552 to 2560 x 1392 DIPs, two of them portrait. It measured the Design, Settings,
  Shared setup and PIN screens at the smallest, portrait and desk sizes among them. The
  Design screen's Properties panel was hidden from UI automation by its tabs' template
  until 2026-12-10, so on 2026-12-09 it was only looked at in screenshots. On 2026-12-10
  each of its four tabs was measured at 800 x 552, 1024 x 720, 768 x 976 and
  1920 x 1032. At each size every target was on screen or scrolled into it, and at least
  48 px. That count leaves out what a finger does not use: the elements drawn on the
  label and their resize handles, which are the label's size (the Elements list and the
  nudge keys reach them); scroll bars, because a finger pans; and the box drawn inside a
  checkbox whose whole row is the target. Targets overlapped only where one is clipped or
  covered: rows and fields half scrolled out of view, and the label under a panel that
  slides over it. Not tested, because
  each needs a display or a touchscreen this development machine does not have, or would
  change its owner's display settings:
  - how text renders at 125% or 150% scaling. Layout is in DIPs, so the sizes hold, but
    the result has not been seen;
  - whether the Windows touch keyboard also comes up over Gumption's own when a finger
    touches a field;
  - that a finger panning a list past its end no longer drags the whole window.
- **No screen reader has read Gumption.** On 2026-12-10, every screen passed Microsoft's
  automated accessibility rules (Axe.Windows, through `tools/Gumption.Accessibility`)
  with no findings, after fixes to each: fields and lists with no name, which a screen
  reader would have called only "edit" or "list". Those rules check that each control
  has a name and a place. They cannot check that the name makes sense read aloud, the
  order the Tab key moves in, or what Narrator or NVDA make of a screen. Neither has
  been tried, and neither has High Contrast: the screens' colours are fixed.
- **A second Windows account saving on the same computer has not been tried.** The
  permissions Gumption gives its machine folder (D7) are tested on folders this
  account made, as is what it logs when it may not give them. That Windows' default
  would have locked a second account out comes from reading ProgramData's permissions
  on this development machine, not from meeting it.
- **Shared sites have been tried from one computer, never from two.**
  - Proven, on 2026-12-09: three copies of Gumption, each with its own machine folder,
    followed one folder, driven by UI automation at 1024x768. They covered:
    - starting a shared site;
    - publishing from the Design screen;
    - a conflict, answered each way;
    - printing while the share was away;
    - a station with no copy recovering on its own when the share came back.
  - Proven the same way, later that day: a running station loading a publish that another
    process installed on its computer, at its next check. With `refuseAfterDays` set to
    86 s, it held labels at the first check past the limit while it ran. It released
    them at the next check, or at once on Reload, when the share came back.
  - Tested against real server software running on the same computer:
    - pyftpdlib, for FTP with TLS;
    - asyncssh, for SFTP with a password and with a key file;
    - WsgiDAV, for WebDAV over HTTPS;
    - moto, for S3.

    Against each, the test publishes, follows, and refuses a stale replace, and an
    untrusted key is refused. To run those tests, set `GUMPTION_TEST_REMOTES` to a JSON
    file listing servers, as `RealServerTests` describes.
  - Proven on 2026-12-16 against an S3-compatible service across the internet: Silo, the
    maintained fork of MinIO's community edition, at its release of 2026-12-07.
    - `RealServerTests` passed against it: the server refused a stale replace both by
      `If-Match` and by `If-None-Match`.
    - Gumption 0.2.0 then published a site there from its shared-setup screen.
    - The same computer's installed Gumption followed the site and loaded it.
    - On 2026-12-16 the same test, signing with a clock 41 minutes slow, was refused
      `RequestTimeTooSkewed`, and Gumption said the clock was 41 minutes behind the
      server's, by the server's `Date`.
  - Not yet tried:
    - a real Windows file share between two machines;
    - Amazon S3 itself, or another provider. Amazon's AccessDenied for a missing file,
      to keys that may not list the bucket, has been answered only by a stand-in server
      in the tests, as Amazon documents it;
    - an OpenSSH, IIS or Nextcloud server. A server that refuses to make the folders
      above the site's has been tried only as a stand-in;
    - implicit-TLS `ftps://`, which pyftpdlib cannot serve.
- **Installing and updating have run on one computer, not at a station (D11).**
  - Proven on 2026-12-11, on this development machine (Windows 11), with Velopack 1.2.161
    and an account not running as administrator:
    - Setup installed a packaged Gumption in 2.5 seconds, with no admin rights.
    - Started on a site whose `updates.source` named a folder holding a newer version,
      Gumption found it, and its Settings showed it under Updates. Pressing Install closed
      Gumption, and 2.6 seconds later the new version was running on the same site and
      settings, and found nothing newer. The download was 180 KB, the change from the
      version before, against 72 MB for the whole package. Velopack packed that change
      only because the trial's folder still held the version before. A release's build
      starts with none, so a release has the whole package alone, and a station updating
      from GitHub downloads all of it (D12).
    - The uninstall removed the program, its shortcuts and its entry in Windows' list of
      apps, and left `C:\ProgramData\Gumption` as it was.
    - Two separate builds of one commit gave byte-identical installers, packages and
      zips, and, once `tools/release/build.ps1` set its codes and times, MSIs (D12). Two
      builds by that script into different folders, one inside this repository and one
      outside any, matched in every file. Both were made on the development machine,
      with SDK 11, not the SDK `global.json` names; the pull request check builds twice
      with that one.
    - The MSI with its codes and times set still opens in Windows Installer, and Windows'
      `expand` unpacks all 450 files of its cabinet. It has not been installed.
    - The Updates section passed the touch audit at 800 x 552, 1024 x 720, 768 x 976 and
      1920 x 1032, and Axe.Windows found nothing in it.
  - Proven on 2026-12-14, on the same machine: a development build, packed as a portable
    copy and pointed at a folder whose feed listed a newer version, found it as it
    started. Its status bar said so, and tapping that opened Settings at Updates,
    offering to install it. With the notice showing, the station passed the touch audit
    at those four sizes, and Axe.Windows found nothing in it at 800 x 552 and 1024 x 720,
    nor in Settings. A second look while Gumption runs has been tried only by the tests,
    which set the clock.
  - The offer moved to About later that day, and was tried the same way: tapping the
    notice opened About, offering the newer version under the build. About passed the
    touch audit at 800 x 552, 1024 x 720, 768 x 976 and 1920 x 1032 with only its page's
    scroll bar found, and Axe.Windows found nothing in it. Install asked for the settings
    PIN in a window over About; Cancel left the offer as it was, with nothing downloaded,
    and the PIN went on to the download. Installing from About was carried through to a
    new version on 2026-12-18, from GitHub Releases (below).
  - The portable zip updated itself, the same day: a copy unpacked from a 0.2.1
    package's zip, its site's `updates.source` a folder holding 0.2.2, installed it from
    Settings. Gumption closed within a second of Install being pressed; Velopack applied
    the package, ran Gumption's after-update hook, and started it again 1.9 seconds after
    it closed, on the same `--config` and `--settings`. It ran as 0.2.2 and found nothing
    newer. Both packages held one development build, so only their versions differed.
  - An installed release updated itself from GitHub Releases on 2026-12-18, the day 0.4.0
    was released. Gumption 0.3.0, on a site that leaves `updates.source` unset and so
    looks at Gumption's own releases, said in its status bar that 0.4.0 was waiting.
    Installed from About, 0.4.0 came back up as 0.4.0. 0.4.0's release holds only the
    whole package, with no change from 0.3.0, so that is what was downloaded (D12). This
    was seen by the person running it, without its log being kept. Not recorded: how
    0.3.0 had been installed, whether 0.4.0 was found as 0.3.0 started or at a second
    look while it ran, and how long the download took.
  - The MSI has been built, and its tables read: for the whole computer, in Program
    Files; WiX's dialogs and pictures, and Velopack's own code, with nothing else of
    WiX's. It has not been installed.
  - Not yet tried:
    - Velopack's Setup and `Update.exe` on Windows 10 LTSC 1809, where Gumption itself
      has run;
    - a station's own Windows account;
    - an update of a copy the MSI installed, which asks Windows for an administrator.
  - Setup hangs if it is given arguments for the program after `--` (D11, under "Ruled
    out"). Nothing Gumption documents passes them.
- Releases (D12): 0.1.0 was made by the release workflow on 2026-12-12, signed, published
  and recorded, and every check in "Check a release" passes on its files, offline too;
  what each prints there is what it printed for 0.1.0. Its publishing job first failed
  getting the App's token, before writing anything, because the environment held the key
  in a form that could not be read; once the secret was set from the key's file, a re-run
  of that job alone finished it. How git-cliff decides a later release's version and
  writes its entries was run against Gumption's own history, with tags set in a runner
  only (#13). Not yet tried: finishing a half-done release, published with main not
  moved; and a rebuild from a release's tag on a machine other than the workflow's.
- **A database item list has been read from SQL Server LocalDB only.** The tests, and CI,
  read LocalDB through the SQL Server driver that comes with Windows, with Windows
  sign-in. On 2026-12-15 the station app ran against it on this development machine,
  checking every minute: a price changed in the database showed at the next check; with
  LocalDB stopped, and later with the database taken offline, it printed from its copy
  and said why; when the database came back online, the next check read it again. The
  preflight report from the database was byte-identical to the one from the same items
  in a file. Not yet tried: a register's own database, another database engine,
  another driver, or a database on another computer. To run those
  tests, set `GUMPTION_TEST_SQLSERVER` to an ODBC connection string for a SQL Server on
  which the tests may make a database, as `TestDatabase` in the tests describes.

## Decisions and design

- [`docs/decisions.md`](docs/decisions.md): what has been settled, why, and what was
  ruled out. US rules only, and Windows only, both for now. The facts live in their
  own program, Larder. Printable documents are made with
  [press](third_party/press/README.md), vendored at a release. One program at a desk
  and at the station; a site kept outside the program; a shared site published whole;
  a version from its release tag; installed with Velopack, and updating itself; a release
  made by a workflow with an App, published, signed for, and built again byte for byte;
  and stations kept as files Gumption writes, edited on its Design screen.
- [`docs/data-model.md`](docs/data-model.md): the proposed data model, with products,
  items and packages, imported snapshots, and the law as versioned rule packs. It
  comes before the Nutrition Facts panel, which needs it.

## Contributing

How to set up, test a change and shape a pull request is in
[`.github/CONTRIBUTING.md`](.github/CONTRIBUTING.md), and the conventions every change
keeps are in [`CLAUDE.md`](CLAUDE.md). Report a vulnerability privately, as
[`.github/SECURITY.md`](.github/SECURITY.md) says, not in an issue.
