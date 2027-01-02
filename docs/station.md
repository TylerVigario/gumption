# At the station

## Printers

Whatever the make, what is sent is the label as rendered and checked —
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

## Guided setup (D15)

Until a station is ready to print its own labels, the station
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

## The menu (D15)

The **☰ Menu** button at the left of the station screen's header
opens a panel down the left of the screen, its entries a finger's size, each with a
line on what it does: **Printed labels** ([below](#printing-a-label-again-d27)),
**Saved runs** ([below](#saved-runs-d40)), **Orders** where the station takes them
([below](#orders-from-another-program-d42)),
**Changed prices** ([below](#tags-for-changed-prices-d29)),
**Set up this station...**, behind the settings PIN,
**Settings**, **Design**, **Reload**, **About** and **Close Gumption**, which waits for
a label being printed. Where this computer's setup comes from is changed on **Sharing**,
from the setup's second step, Settings' Sharing section, or the screen shown when the
setup cannot load, where Settings cannot open ([below](#when-nothing-can-print-d65)).
Tapping beside it, its own Menu button, or Esc closes it. A panel, as point-of-sale
programs keep these, rather than a menu bar, whose items are sized for a mouse pointer.

While the station starts, reloads or takes new settings, it waits for its database or shared
folder to answer, and says so once that takes more than half a second (D46). Nothing prints
until it is done, and of the menu only About and Close Gumption can be used.

## When nothing can print (D65)

What stops a station takes the place of its screen, in words. **Reload** tries again, which
is enough for a server that was off for a minute. Beside it is a button for the screen that
can put it right, behind the settings PIN and opened where the fault is:

| What stops it | Button |
|---|---|
| the product list or the facts table cannot be read, and this station has no copy of it | **Stations...**, on its List, where the connection or the file is |
| this computer cannot sign in to the database | **Password...**, the same place, at the password |
| an error in a station, this one or another | **Stations...**, on that station and that part |
| an error in a design | **Design...**, on that design |
| the station this computer was is gone | **Settings...** |
| the shared setup has not come, or its copy here is too old | **Sharing...** |

A file that Gumption cannot read at all has no button. The message names it.

## When the product list or the facts are old (D86)

A line at the foot of the screen says so, and how old they are, once that is more than the
station's setup allows without a word: a day, unless it says otherwise. Labels still print, and
what was changed or stopped since is not on them. After a week no label prints, and the line
turns red. Each product says the same when it is picked.

Where the product list or a facts table is what is old, its share, its service or the register's
computer has not answered since. Once it does, the line goes by itself, in ten minutes at most;
**Reload** in the menu looks at once. Where it is **Larder's file**, the station reads it well,
and the file itself is old: it has to be made again in Larder, or copied here again.

**A file dated ahead of this computer's clock** is said there too. Check this computer's date
and time first, since the labels are dated by it.

The times are set on Stations ([Product data](product-data.md#offline)).

## The product list (D74)

Each row has the product's name, its size, its item number and its price. The size is the
count and the weight that Gumption has for it, such as **14 oz** or **6 count, 3 oz**, so two
sizes of one product can be told apart; a product weighed as it is packed says **by weight**.
One with no size has neither recorded: see [Product data](product-data.md).

**Columns**, beside the search, shows more with each product, such as a color or a brand
(D76). Tap up to three of the list's columns, and the list changes as you do. **Clear** takes
them out again. They show in a line under the name on a wide list, and after the size on a
narrow one. The choice is this computer's, changes no label and needs no PIN.

A station can also have every list show some of them (D75), when products look the same
without: that is on [Stations](sites-and-stations.md#stations), under List. Those are always
there, and count toward the three.

**Search** takes an item number, or any words of the name, the size and whatever else is
shown, in any order: `almonds 14`, `almonds 14oz`, `bars 6ct` and `shirt blue` each work. A
number alone is looked for in item numbers and names only.

Wherever else a product is named, such as in Review or a message, its size and what the
station has every list show go with it, unless the name has them already. What was added with
Columns is in the list alone.

If two products still look the same, the list's problems say so, with their item numbers: on
Stations, and in the [preflight](#test-printing-from-the-command-line).

## What the marks in the list mean (D53)

Each product is checked as the list loads, on its usual design: the one its template code has
at this station, or else the station's own.

| Mark | What it means |
|---|---|
| green disc | its label prints |
| amber triangle | its label prints, and something about it needs a look, such as no allergen statement |
| red octagon with a cross | its label cannot print, such as one with no ingredients recorded (D66) |
| gray ring | not checked yet |

The status bar counts each. Pick a product to see why it has its mark. A note under its
label says so in brief; tap it for all of it, and again for less (D53, D63):

| Note | What it means |
|---|---|
| **Prints, but:** amber, with the triangle | what needs a look. It does not stop anything printing |
| **Will not print:** red, with the octagon | what stops the label, and only that |
| **Not ready to print:** plain, with the ring | the label waits for something to be entered, such as a lot code. Nothing is wrong |

Choose another design for a product and its mark is for that design, as its label is, and the
counts with it (D78). **Usual**, under the picker, then names the design it would have had,
and the open list marks that one. The other products' marks stay as they were: the next one
picked is on its own usual design. A ticked product keeps the design it was ticked with, and
that design's mark. To see how every product does on one design, use
[Checks](designs.md) on the Design screen.

The note is about the label on the screen, so with another day chosen, or something still to
enter, it can differ from the mark in the list. What an amber or a red one names is put right
in the product list, the facts or the design: see [Product data](product-data.md).

The two marks mean the same on every screen. An octagon is beside whatever stops something,
such as a label that was not printed or a setup that was not saved, and a triangle beside
what only needs a look.

## The day a label is dated (D25)

A label's `{packDate}` is today, and its `{bestBy}` counts from it. A station may let its
staff choose another day, for food packed yesterday and labeled now, or labels printed the
evening before: Stations sets how many days back and ahead, on Labels, as *Pack dates
staff may choose*, and it is none until set.

Where it is set, the days are a list under the design, today's chosen, each with its
weekday. While another is chosen:

- the list is marked, and **Print** changes colour and says the day;
- it stays from product to product and print to print, for a batch, until today is chosen
  again or the day turns. Labels are then dated today again, and the screen says so. If
  Print is pressed before the screen has, nothing prints until it is pressed again;
- a label whose best-by date would already have passed is not printed.

The print log's `packed` column says the day each label was dated, whether or not its
design prints one.

## What a label asks for (D26)

A design may ask staff for something as its label is printed, such as a lot code
([Designs](designs.md)). Each question is a field over the preview, which shows the answer
as it will print. One the label waits for is marked, the note under the label
names it, and Print stays off until it is entered.

An answer is for the product it was entered for. It stays from print to print, and is
cleared when another product is picked, **Reload** is pressed or the day turns, so that
one product's lot is never on another's label. A keyboard or a scanner that types as one
fills the field; a finger on it brings up the on-screen keyboard, whose letters are
capitals.

The print log's `entered` column keeps what each label was given, as `Lot code: A17`.

### Which recipe (D84)

A food's recipe changes, and for a while stock of both is on hand. Where a station reads
[Larder's file](product-data.md#from-larder-d84), and stock of more than one recipe may be
there, **Which recipe** is asked over the preview. Open it to see each recipe and how to tell
its stock: from which day, what differs, or a best-by date or lot to look for. Nothing prints
until one is chosen, since the two may have different allergens. The preview shows the newest
meanwhile.

It is not asked for a shelf tag, for a product with one recipe, or where Larder says which one
an item number is. A recipe whose words are not approved can be chosen, and the label says what
it waits for. The print log's `recipe` column keeps the product and the recipe, such as
`example:trail-mix 2`.

## Numbered labels (D41)

Where a design prints which label of the print each is, such as "Box 3 of 12"
([Designs](designs.md)), the quantity is how many are in the whole set, and the preview shows
the first. **Label numbers (optional)**, over the preview, prints only some of the set: `7`,
or `7-12`. Empty, it prints them all. It is cleared once they print.

**A lost or spoiled label** is printed again from **Printed labels**. A set there comes back
with its quantity, and Print stays off until the numbers to print are entered, so that box 7
comes out as "7 of 12" again and not as "1 of 1".

Every label of the set is checked before the first is sent, and the set goes to the printer
as one job. If the printer stops part of the way, the message says how many had been sent:
look at which came out, and print the rest by their numbers. The print log's `entered`
column keeps which printed, as `Label numbers: 7 of 12`.

In a run, each set is a line of its own, so two sets of 12 are never one of 24.

## Packages weighed as they are packed (D30)

For a product whose `weighed` is `yes`
([Product data](product-data.md#packages-weighed-as-they-are-packed-d30)), the first field
over the preview is **Net weight (lb)**. The number pad types it, since the quantity is
always one: digits go in from the right, as on a register, so 1, 5, 3 is `1.53` and 8, 0, 0
is `8.00`. On a keyboard, type what the scale shows, with its point and two places; anything
else is refused, so that a point left out does not become a price. If the scale shows more
places, leave the rest off, which never overstates the package.

One label prints at a time, and the weight is then cleared, so the next package cannot take
the last one's. In a run, each package is a line of its own. A lost label is printed again
from **Printed labels**, with its weight; the price is today's.

**The scale** is not connected to Gumption. It has to show the *net* weight, with its tare
set for the package, and to be one the law lets you sell by. Some states ask for approval of
a program that is connected to a scale and works out the charge; Gumption has none, and
reads no scale.

## Printing a label again (D27)

**Printed labels**, first in the station's menu, lists the last 200 prints in this
station's print log, newest first, each with its time, how many, the day it was dated and
what was entered for it. Choosing one fills the station screen with that product, design,
day and those answers, one label to print; nothing prints until the preview has been
checked and **Print** pressed.

It is the same label where nothing behind it has changed: the product's price, its
statements and the design are today's, not kept with the log. What could only print as a
different label is listed and not offered, saying why:

- a product that has left the list, or a design that has gone;
- a day this station may not choose, on a design that prints the day. Labels are printed
  again after the day they were dated only where Stations allows
  [days back](#the-day-a-label-is-dated-d25);
- a best-by date that would now be later than the one first printed, because the
  product's shelf life has been lengthened. The print log's `bestby` column keeps the
  first; a print from before the log had that column cannot be compared.

Each is called what it was when it printed: the log keeps the size, in its `size` column.

A station with no `printLog` has nothing to list.

## Printing several products (D28)

**Tick the box beside each product.** Ticking one shows its label, and the number pad sets
how many: the row then says so, such as **x 12**. The day, the design and anything the label
asks for, such as a lot, are set on the screen as always. Tapping a row away from its box
shows that product without ticking it. Tapping one that is ticked shows its label as it was
left, and what is changed there is changed in what will print (D52).

While anything is ticked, **Review** stands where Print does, with how many products and
labels, so nothing on that screen prints. **Clear** beside it unticks everything, once it
has asked. A search hides ticked products and does not untick them. What is ticked is called
a run, and Review lists it:

- **Print** sends them all, in the order listed;
- **Print only this** sends the one chosen, for putting each product's labels on before the
  next come out;
- **Change** shows one on the station screen, and **Remove** takes one out;
- **Add another** puts in a second label of the same product, for another lot or day,
  another weighed package or another numbered set. The product's row then says how many in
  all.

**One roll at a time.** Labels of one size are kept together. With more than one size, Print
sends those on the first, then says which roll to put in.

**Every label is checked before the first prints.** If one cannot print, none does, and the
run says which and why. If the printer refuses one partway, the run stops there: what was
sent is no longer ticked, and Print carries on with the rest. *Sent* means handed to the
printer, or to Windows for it: labels lost to a jam after that are printed again from
[Printed labels](#printing-a-label-again-d27).

A run is this station's, and goes when Gumption closes or changes station, unless it is
[saved](#saved-runs-d40).
Each label keeps the day it was dated, so a run left overnight prints that day, or,
where the station does not allow it, does not print.

### Saved runs (D40)

**Save the run**, in Review, keeps its products by a name such as "Morning": the design and
how many labels of each. **Saved runs**, in the station's menu, lists them, to open or delete.

**Opening one prints nothing.** Its products are ticked, dated today, and are changed,
removed or printed as any others. That changes this printing only: to keep a change,
save the run again under the same name. Printing does not use a saved run up.

- **The day, a lot, a weight and anything else entered are not saved**, since each belongs to
  one day's packing. A label that asks for one says it is not entered: **Change** puts it on
  the screen to be given it. Print refuses a label that must have it, and prints one where it
  is optional without it.
- **Labels are made anew**, from the product list and the design as they are when it prints.
- **A product no longer in the list, or whose design is gone, is left out**, and the run names
  it. The saved run still has it, until it is saved again.
- A run opened while others are ticked adds to them. A product already there on the same design
  is left as it is.

They are kept on this computer, for this station, in `runs` beside its settings.

### Orders from another program (D42)

Another program, such as an order system, can leave files in a folder for the station to
print from, and so can a person with a spreadsheet. A station takes them once its `orders`
setting names the folder ([Sites and stations](sites-and-stations.md)). **Orders**, at the
top of the station screen while any wait and always in its menu, lists them, oldest first.

**An order prints nothing by itself.** **Open in the run** puts its products in the run,
dated today, and Print there prints them, one roll at a time and every label checked first,
as any run. **Put away** takes one off the list without printing it.

An order is a CSV file or an Excel workbook with one sheet, a row for each product:

```csv
item,quantity,design,Lot code
100001,12,,A17
100002,3,shelf-2x1,
```

- `item` is the item number in the station's product list, and `quantity` how many labels. A
  row with no quantity, or 0, asks for none, so a list of everything made will do.
- `design` may be left out. It is a design's id or name; without one, the product's own.
- A column headed with something the design asks for answers it: here, `{ask:Lot code}`.
  Other columns are passed over.
- A row whose product, quantity or design Gumption cannot find or read is left out of the
  run, which says so and why. So is a product weighed as it is packed.
- A file that is not whole, such as one with a row cut short, is listed with what is wrong
  and is not opened. Nor is one of more than 1,000 products, which is likely another list.

**Once every row has printed, the file moves to `done`**, inside the folder. Until then it
stays, and offers only what has not printed, even if Gumption closed in between. So an order
with something left out waits until that is put right, or it is put away. Nothing is
deleted. *Printed* means handed to the printer, as for any run.

**For the program that writes them:**
- write the file under another name, such as `monday.csv.tmp`, and rename it when it is
  finished, so that it is never read half written;
- give each order a name of its own. A file written again under the same name replaces the
  one waiting, and is a new order, all of it still to print;
- the folder is looked at every 15 seconds.

## Tags for changed prices (D29)

**Changed prices**, in the station's menu, lists the shelf tags that show a price the
product list no longer has, each with both prices and when it was printed. **Add all to a
run** puts them in a [run](#printing-several-products-d28), as many of each as were printed
last; **Add only this** puts in the one chosen. Once printed, a tag is off the list.

A **shelf tag** is a design that prints `{price}`, and neither a day (`{packDate}`,
`{bestBy}`), nor anything staff enter, nor a price in its barcode. With more than one such
design, the window asks which.

**The price on a tag** is the one in the print log, in its `price` column, for the last tag
of that design printed at this station. So Gumption does not know the price on a tag printed
before the log kept it, printed at another station or made elsewhere, and says how many
products that is. **Tags already up are right...** has staff check the shelf and say so:
those products are kept in the log at today's price, as prints of 0 labels, and are listed
once a price changes. Until then, or until a tag is printed, they are not.

**The price now** is the product list's, read again as the window opens, so a price changed
at the register a moment ago is found without waiting for the station's next read of it. The
window says so, and when the list is a file, when that was written: a register's export is
only as new as its last one. When the list cannot be read, or labels are printing, it says
which day's prices it compares instead.

Only `{price}` is compared. A changed name, or a sale or unit price in a field of its own,
is not noticed.

## Settings

**Settings**, in the station's menu, opens this machine's
settings, sized for a finger on a touchscreen: which station this PC is,
the printer (picked from those installed, with the language and resolution
detected), how to print, language, resolution, rotation, darkness and speed, a
network printer's address on an on-screen keypad, **alignment per label stock** with
arrow buttons. The station's product list, and the database password this computer keeps
for it, are set in the guided setup and on Stations, not here. The route it will take is shown
live; **test pattern** and **test label** print with the settings as edited, before
saving. A **PIN** is optional and set on the screen itself: set or change it, turn
it off for this computer, or follow a shared `settingsPin` from the configuration. Where
it is asked for, it is tapped on a keypad or typed on a keyboard, with nothing to click
first: Enter answers OK, Esc cancels, and Backspace and Delete take off one digit or all
of them. A new one, of 4 digits or more, is entered and then entered again in the same
window, which starts over if the two differ. This computer's own is stored salted and slowly hashed (PBKDF2 with SHA-256, 600,000
iterations), so the settings file does not give it away. It keeps settings from being
changed by accident; it is not security, since a few digits can all be tried by someone
who has the file. These settings are the machine's own: kept in
`C:\ProgramData\Gumption\settings.json`, apart from the site's configuration and
outside the program folder, so an update or a new design never loses them.

A copy of that file is kept beside it, in `settings-kept` (D62). When the file is damaged or
gone, as after a power cut, Gumption reads the copy, puts the file back from it, and says so
once in the status bar. The damaged file is kept in the same folder. If the copy cannot be
read either, **nothing prints**: which station the computer is, the shared setup it follows
and its PIN are not known, and the site's default station may be another store's. The screen
says so, and **Set up this computer again** opens the guided setup, which asks for each. To
start a computer's settings again on purpose, delete `settings.json` and `settings-kept`
both.

## About

**About** in the station's menu, and the Design screen's **About** button,
show which build this is, with, on the station's, or where the Design screen is the
program (D45), its updates (D11): what was last found, **Look now**, and
**Install ... and restart** while a newer version waits. They show its copyright (`Copyright` in `Directory.Build.props`), that Gumption is free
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

## Gumption's log

Gumption logs what it did and what went wrong, errors on any thread included, one file a
day in `logs\` beside the settings file:
`C:\ProgramData\Gumption\logs\gumption-<yyyymmdd>.log`, where a site's print log usually
is too. Each day's file is kept for 90 days. Each time the station loads, every problem
its configuration has is written there in words, with where it is, so a configuration
that stops a station can be read from somewhere else. A station and a Design screen open
at once on one computer both write to it. `--Logging:LogLevel:Default=Debug` logs more. The log
is Serilog's file sink behind .NET's standard `ILogger`.

## Which build

Each run's log starts with the build, as the bottom of the Settings
screen shows it: `Gumption 1.2.0 (commit abc1234)`. The version comes from the release
tags (D10): a commit tagged `v1.2.0` builds as 1.2.0, and the commits after it as
`1.2.1-alpha.0.<n>`. Before the first tag, builds are `0.1.0-alpha.0.<n>`. The commit is
added by the .NET SDK; a build from uncommitted changes shows the commit they were made
on. Built outside git, such as from a release's source archive, the version is the last
release the tree records, with no commit: exact from a release's own archive, and the
release a later commit follows otherwise. Build from a clone, or give the version with
`-p:MinVerVersionOverride=1.2.0`.

## Touch

Gumption assumes a touchscreen: large targets, finger scrolling, on-screen
keyboards and keypads, segmented choices instead of small drop-downs, and on the Design
screen finger-sized handles at any zoom, arrows that nudge the selected element, a full
keyboard that comes up when a finger touches a field, and a label that fits itself to
the window.

## Working from a keyboard (D54)

Every screen works from a keyboard alone, and what has the keyboard is outlined.

| Keys | What they do |
|---|---|
| Tab, Shift+Tab | go to the next button, field or list, and back |
| Enter or Space | press the button; held down, Enter presses it once |
| arrow keys | go through a list, the open menu, or the number pad |
| Space, in the product list | ticks the product, or unticks it |
| 0 to 9, Backspace, Delete, at the quantity | type it, take off a digit, start again |
| Esc | closes the menu and the choice of columns, answers a question with the choice that changes nothing, and closes About and the lists the menu opens |

A tap on a button leaves the keyboard where it was, so a field being typed in keeps it.

## With a screen reader (D55)

Gumption says what a person looking at the screen would see happen: that a label printed or
why it did not, why a label will not print, what is being read or checked, a changed
quantity, how many products a search found. "NOT PRINTED" interrupts what is being said;
the rest wait their turn.

Each step of the guided setup is said as it opens, with the keyboard at its heading, from
where the Tab key goes on to what the step asks (D60).

The label's preview is described by the words on the label, from the top down, with a
barcode's data and each line of a Nutrition Facts panel. It is there to be read before
printing, and is not said unasked. Each screen's title and parts are headings.

## Colors and contrast (D56)

With one of Windows' contrast themes on (Settings, Accessibility, Contrast themes; in Windows
10, Ease of Access, High contrast), Gumption's screens take the theme's colors, and follow it
when it is turned on, off or changed. What is ready, needs a look or cannot print is then
told by its mark's shape and its words. The label stays black on white, as it prints.

A site's `branding.accent` in `gumption.jsonc` can be any color. Words on it are white or
black, whichever can be read, and a pale one is darkened where it marks an edge.

## Text size (D57)

Gumption's text is as large as Windows' setting asks (Settings, Accessibility, Text size; in
Windows 10, Ease of Access, Display, "Make text bigger"), up to 225%, and follows it when it
is changed. Words take more lines rather than being cut, and screens change to their narrower
layouts sooner. On a small screen with much larger text the station scrolls once the keypad
can give up no more height. The label does not change: its text is the design's.

## Any display (D9)

Every screen lays itself out for the window it has, from 800 x 552
DIPs (an 800x600 screen less its taskbar) up, landscape or portrait. On the station
screen the label preview grows with the screen, and on a portrait or narrow screen the
preview and the keypad sit under the products.

## Test printing from the command line

`Preflight --printers` lists this machine's
printers and how each station would print; `Preflight --print-to "<queue>"
--test-pattern` prints the measurable test pattern (a 1" square, a ruler along the top
edge and another down the side numbered in inches, a barcode, legal-floor text) through
the route a station would use, and `--dry-run` only saves the picture. It prints on any
stock, with what fits: a smaller square and shorter text on a smaller one, and on the
smallest, such as a 1.25 x 0.4" price tag, the outline and rulers alone. The pattern's
top ruler belongs on the label's top edge, over any pre-printed art. On pre-printed
stock a pattern that has slipped onto a blank panel can look the tidier of the two.
