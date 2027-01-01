# Sites and stations

## A site, its stations, and each computer

What Gumption is told is kept at three levels, each changed in one place:

- **The site** is what the whole business shares: `gumption.jsonc`, written by hand once
  (the branding, the shared PIN, the default station, updates, and how a shared site is
  kept), the designs and label sizes, the fonts they bring (D49), and the stations.
- **A station** is a place where labels are printed, such as one store's counter: its
  name, its default design, where its products come from and which column holds what,
  which design each kind of product gets, and values such as the packer line. It is a file in the site (D14), written by
  **Stations** and the guided setup (D15). Every computer that is
  that station reads the same list in the same way, so two stores can share designs and
  print their own products and prices.
- **Each computer** keeps its own: whether it prints labels or designs them (D45), which
  station it is, its printer and how labels sit
  in it, its PIN, the shared site it follows, and the password of its station's database
  user, encrypted so that only it can read it. They are in its `settings.json`, and a copy
  kept beside it ([Settings](station.md#settings)), which no other computer has: written by **Settings**, and the password by the product list
  panel, where the rest of the list is set.

A shop with one computer has all three on it; they part once a second computer, or a
second store, prints the same designs.

## Where a site lives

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

## Several stations, one site

Computers that should print the same designs **follow a shared site** (D8). One place
holds it, and each computer prints from its own checked copy, so it keeps printing when
the network does not work. Set it on **Settings → Sharing**; the screens call a site a
*setup* (D8). A station whose setup cannot load offers the same screen beside its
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
- **The Design screen and Stations edit a working copy, and publish it** to every computer
  that follows the site, so Save reads **Publish** there. The computer that published
  changes at once. Each of the others looks between prints every `siteCopy.checkMinutes`
  (10), and as staff pick a product if it has not looked for a minute (D64). Nothing waits
  for that: a label printed within a second or two of the pick may still be the old one.
  **Reload**, in the station's menu, looks at once.
- **Each screen publishes what was changed on it** (D73): the Design screen its designs and
  stocks, with their pictures and fonts, and Stations the stations, with their lists and the
  rest of the setup. What waits on the other screen stays on this computer. Both say what
  is not published yet, under their header, and what a publish left. If what is sent does not
  work without something that waits, such as a station on a new design, Publish names it
  and offers to send both. A file changed by hand in the working copy,
  `C:\ProgramData\Gumption\shared\work`, counts as a change too.
- **What staff have begun stays** when a station loads newer designs, or a changed product
  list, under them: the product picked, how many, what they entered and the day. If the
  label itself changed, the status bar says to look at it again. A product, a design chosen
  by hand or a pack day that is no longer there is let go, to be picked again.
- **An open Design screen looks too**, as often, and when someone comes back to it. With
  nothing unsaved there it opens the newer designs and says whose they are. With a change
  unsaved, a field being typed in or another window open over it, it leaves them and says
  that newer ones are published.
- **Every publish is kept at the location**, so the Design screen can put one design back
  as it was in any of them ([Earlier versions](designs.md#the-design-screen)). Deleting old
  files from `snapshots/` ends how far back it can go, and nothing else; the one that
  `current.json` names must stay.
- **If someone published after this copy was made**, Publish adds these changes to theirs. Only
  for a design, a station or a file that both changed does it ask whose to keep.
- **If the location cannot be reached**, the change stays saved on this computer,
  unpublished. Every computer, this one too, prints the last published designs until it
  is published.
- **Each computer says on screen who published what it prints**, and since when it has
  not been able to check. It warns after `siteCopy.warnAfterHours` (24) and stops
  printing after `siteCopy.refuseAfterDays` (7); either can be turned off. Both count
  from the last check that found its copy the latest, whether the checks since failed or
  are still under way, as after a computer has been switched off.
- **A setup a computer refused**, for a font it lacks say, is tried again when Gumption
  there is started again.
- **The print log's `site` column** names the snapshot each label came from.

**Security.**
- Passwords are stored encrypted for the computer, never in plain text.
- An unencrypted location is refused unless allowed.
- A server whose key Windows does not trust, and every SFTP server, is accepted only by
  the key set as trusted. **Try it** shows the key a server presents, to check with
  whoever runs it before trusting it.
- A snapshot is checked file by file before a station uses it.

## Stations

Each station is a file of its own in the site, `stations/<id>.json` (D14); the
starter's is `stations/station.json`, which names no product list and no packer line
until its guided setup has them (D15). **Stations**, in the station's menu behind the
same PIN as Settings, edits each of them, listed beside the one shown, whichever
computer it is opened on; at a desk, the Design screen's **Stations...** button opens
it, beside *Preview for station*. Save writes the station as the Design screen writes a
design, publishing it to a shared site. Opened from the Design screen, it shows what is
unsaved there too, and what is left unsaved is saved with the designs. On a shared site it
is then published from Stations.

The station picked is shown in five sections, chosen above its page (D18): **Station**,
its name and how each other section stands; **List**, all that is read of its products;
**Rules**, what is done to it; **Review**, its products as the rules read them; and
**Labels**, what its labels print. The parts of List, Rules and Labels are folded to a line
each (D72), which says what is set and whether it needs a look; tap one to open it. One with
something to do in it is open already. Each section, and each station in the list, says its
problems and its unsaved changes in words, such as *Rules, 1 problem, changed*; a bar under
the sections opens the part with a problem. Moving between them asks nothing and loses nothing,
and Ctrl+Tab goes to the next. Save saves them all; it refuses a station with an error
the configuration could not load, and saves one that only lacks what its guided setup
asks, saying so. On a window narrower than 760, the station list is a page of its own.
Stations sets:

- the station's **name**;
- the **design** a product prints with when it names none;
- its **product list**: a text file, the encoding it is saved in and what separates its
  values; an Excel workbook and its sheet; or a database; and **Test**, which reads it.
  **Which column gives what** has a row for each field the site's designs read, offering the
  list's columns, and beside them the item values' where only chosen ones are read; then the
  first products as they read. The row for `approval` asks for somebody's approval of what a
  label says, once a column is chosen, and what counts as approved is then asked below the
  rows ([Approval](product-data.md#approval-d80-d81)). A file
  in the site's folder goes with the site; one named by a full path elsewhere, such as
  where a register saves its export, is read by each computer at the station there;
- its **product facts** (D82), where ingredients and allergens are kept in a file of their
  own: the file, which of its rows are in use, and how a product finds its row, by a column of
  the list or by a linking file, which also says which store the station is at
  ([Facts](product-data.md#facts)). Or the file Larder makes for a store, and then only
  whether the station is at that store ([From Larder](product-data.md#from-larder-d84));
- **what else the list shows** (D75) of each product, on every computer at the station,
  besides its name, its size, its item number and its price: up to three columns, such as a
  color or a brand, each offered with a value from it. When products look the same in the
  list, it says so, and names a column that would tell them apart if there is one. What one
  computer's list shows besides is chosen [there](station.md#the-product-list-d74) (D76);
- **which design each product gets**: the list's column that says which kind each product
  is, such as a department, and for each of its values a design, or the station's own.
  Each value the list's products carry is a row, with how many carry it, and so is each
  the station gives a design though no product carries it now, so it can be taken away.
  A column of more than 40 different values, such as the item number, is not one of kinds
  of product, and its rows are not offered. With no column chosen, one headed `template`
  is read, as every field's own name is. Staff can still choose another design at the
  counter;
- which of the list's **rows** it reads, the **weight rule** and the **item values**
  ([Rules and item values](product-data.md#rules-and-item-values));
- the **values** the designs name as `{station.…}`, such as the packer line.

The product list and its columns are set in the same panels on Stations and in the guided
setup's products step, so whichever a station is set up with, it asks the same questions and
says the same of what it read. It holds what this computer keeps of the list too: the
**database password**, for this computer's own station, which **Keep password** keeps in
this computer's settings and never in the station's file. It publishes nothing, on a shared
setup too. A computer whose Settings once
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
  it, its offline copies of the items and the facts, its saved runs and the columns chosen
  for its list are kept under it,
  and the print log records it.
- `name`: the station screen's title, after the business's name, and what Settings →
  Station and the Design screen call it.
- `template`: the design a product uses when it does not name one. `templateCodes` maps
  a product's `template` field to a design, per station, because the same code can
  mean different designs at two stores; the list's column it is read from is
  `products.columns.template`. Stations sets both, as *which design each product gets*.
- `printer`: how the station prints until a computer's **Settings** saves a printer for
  it; from then that computer uses its own, every printer setting of it
  ([Printers](station.md#printers)). Until a printer, or pictures of the
  labels, is chosen, the station is not ready and its setup asks (D15); pictures are saved
  in `outputFolder`.
- `products`: the product list's `kind` (`"csv"` unless set, `"excel"` or `"odbc"`) and
  `path`; for text its `encoding` (`"utf-8"` unless set, or e.g. `"windows-1252"`) and
  `delimiter` (`"comma"` unless set, or `"tab"`, `"semicolon"` or `"pipe"`), and for a
  workbook its `sheet`; its `columns`; `alsoShow`, up to three columns or other fields the
  list shows of each product too, such as `["color", "brand"]` (D75); its `include`,
  `includeAny` and `exclude` filters ([Product data](product-data.md)), its `rules`, their
  `cases` and `itemValues` ([Rules and item values](product-data.md#rules-and-item-values)), its
  `facts` join, a workbook's sheets named by `sheet` and `keysSheet`, and `offline` copy
  ([Product data](product-data.md)).
- `values`: fixed text a design names as `{station.<key>}`, such as `packedBy`, the
  packer line food labels carry (21 CFR 101.5): who packed it, and where. A line whose
  values are all empty hides itself, so a station that leaves empty a value a design
  prints in a regulated line is warned of it in the checks, the preflight reports each
  of its labels for review, and the station is not ready until its setup has it (D15).
- `dateLabelLaws`: the states whose law on the words beside a best-by or use-by date
  applies where this station's food is sold: `["US-CA"]`, `["US-NY"]`, both, or `[]` for
  neither (D24). It has no default, and the checks warn while it is unset and a design the
  station prints has such a date. New York's law applies to food made from 2028-07-01:
  until then the preflight says which labels it will refuse, and they print. Stations sets
  it on Labels, as *Date-label laws*. It is newer than 0.4.2, which passes over it and
  takes it out of the file on a save.
- `packDaysBack` and `packDaysAhead`: how many days before and after today staff may date
  a label at the station ([At the station](station.md#the-day-a-label-is-dated-d25)), from
  0 to 365 each. Neither is allowed unless set. Stations sets them on Labels, as *Pack
  dates staff may choose*. They are newer than 0.4.2, which passes over them and takes them
  out of the file on a save.
- `printLog`: the CSV every print is added to; leave it out for none. Its `packed` column
  is the day the label was dated, `entered` what staff entered for it, `bestby` the
  best-by date it carried, `price` the price, and `size` the product's weight or count
  and what else its list showed of it (D75). A log
  begun before a column was added is given it.
- `orders`: the folder another program leaves orders of labels in, for this station to print
  ([At the station](station.md#orders-from-another-program-d42)); leave it out for none. It
  has the `folder`; where the files head their columns otherwise, `columns` with their
  `item`, `quantity` and `design`; and for CSV files the `delimiter` and `encoding`, as
  `products` has. Give each station a folder of its own: two that shared one would both
  print what is in it. No screen sets it. It is newer than 0.4.2, which passes over it and
  takes it out of the file on a save.

  ```jsonc
  "orders": { "folder": "C:\\Orders", "columns": { "item": "SKU", "quantity": "Qty" } }
  ```

**A setting Gumption does not know** does nothing, and is warned of wherever the
configuration's problems are listed, naming the file, the place in it and, for a slip such
as `inclde`, the setting it is nearest to. It is left in the file when Gumption saves the
station or the design it is in, since it may be a newer Gumption's: the stations of a
shared site are rarely all updated at once, and any of them may save (D23). To be rid of
one, take it out of the file by hand. Gumption 0.4.2 and earlier say nothing of such a
setting, and a save there takes it out.

**`null` in a file written by hand** is an error wherever a setting has no meaning for it,
naming the file and the place, such as `stations/station.json $.products.rules`. Give the
setting a value, or take it out to have its default (D77). It has a meaning where this guide
or another says so, such as an offline copy's `refuseAfterDays`, where it is never.

`gumption.jsonc` keeps what the whole site shares, set once: its branding, the
Settings PIN, the default station, how a station treats its copy of a shared site,
updates, and where the designs are. A station written in its `stations`, as every
station was before D14, still loads. The first Save that changes it moves it to its
own file, and takes its entry, with the comments inside it and directly above it, out of
`gumption.jsonc`. That is the one change Gumption makes to `gumption.jsonc`: the rest
stays byte for byte as it was written, and the change is read back before it is written,
or not made. An id in both places is an error, naming both. A station's problems name
its file, as `stations/station.json $.printer.dpi`.
