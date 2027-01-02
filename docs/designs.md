# Designs and label sizes

Nothing about a label is in code. Two kinds of file, one per item, under a
configuration's `designs/` folder:

- **`stocks/<id>.json`** — a label stock: width, height, the pre-printed artwork used
  for previews (never printed), notes. A new label size is a new stock.
- **`templates/<id>.json`** — a design: which stock it is printed on, and its elements.
  Elements are **text** (fixed size or auto-fit, wrap, align, rotate, conditional),
  **regulated text** (fitted from the legal floor up, refused rather than shrunk),
  **barcodes** (Code 39, Code 128, UPC-A, EAN-13, QR Code, Data Matrix, GS1-128 and GS1
  DataMatrix, in whole dots, rotate),
  **images** (PNG, JPEG, BMP, GIF or TIFF), **boxes and lines**, and **Nutrition Facts
  panels** ([below](#a-nutrition-facts-panel)). Fields come from
  the product, the station and the date: `{name}`, `{price:0.00}`, `{netQuantity:upper lb-oz grams}`, `{ingredients}`, `{packDate:yyjjj}`,
  `{station.packedBy}`, and any column of the data. A number takes a .NET number format,
  and a whole number also pads: `{plu:D5}`.

**A date after the packing date.** `{bestBy:MM/dd/yyyy}` is the packing date plus the
product's `shelfLifeDays` ([Product data](product-data.md#best-by-and-use-by-dates)). The
words beside it are the design's: `BEST if Used by {bestBy:MM/dd/yyyy}` for a date after
which quality may fall off, `USE by {bestBy:MM/dd/yyyy}` for one the food should be eaten or
frozen by. Which it is, is the labeler's to judge. **Insert** on the Design screen offers
both, in words both states below take. A station names the states whose law on those words
applies where its food is sold (`dateLabelLaws`,
[Stations](sites-and-stations.md#stations)), and there:
- **other words are refused**, naming the ones to use, letter case and all. They start a
  line, or follow a number or a mark. A date alone in its element may take them from
  another element that prints nothing else, such as a small caption over a large date;
- **"sell by" is refused** in any text element, whatever date it is beside.

Only `{bestBy}` is known to be such a date. The words beside a date a list gives in a
column of its own, or one typed into a design, are not checked, but for "sell by".

**A package weighed as it is packed.** For a product whose list says it is `weighed`,
`{netQuantity:upper lb-decimal no-man-wt}` states the weight staff type and `{totalPrice}`
prints its price: [Product data](product-data.md#packages-weighed-as-they-are-packed-d30)
says what each needs.

**A price in the barcode**, for a register to charge, is `{barcodePrice}`
([below](#a-price-in-the-barcode-d31)).

**A case's barcode**, a GS1-128 or a GS1 DataMatrix with the item number, lot, date or
weight a warehouse scans, is [below](#a-barcode-for-a-case-d35).

**Something staff enter at the counter.** `{ask:Lot code}` asks for "Lot code" as the label
is printed, and prints the answer; the words after the colon are the question, and are the
design's. A label is refused until it is answered. `{ask:Lot code (optional)}` may be left
empty, and a line with nothing else to print goes with it. It works in a text element, a
barcode's data and a `when`; the same question in several places is asked once, and an
element left out of a product's label asks nothing
([At the station](station.md#what-a-label-asks-for-d26)). The Design screen and test prints
show the question where its answer goes. The preflight leaves answers empty, so it cannot
say whether one will fit: a label it does not fit is refused as it is entered.

A Gumption from before this prints the label without the answer and says nothing, so on a
shared site update every station before a design asks.

**Which label of the print it is.** `Box {labelNumber} of {labelCount}` prints "Box 1 of 12",
"Box 2 of 12" and so on, one label each, for a quantity of 12. The numbers start again at 1
with every print and every product, so they are not serial numbers: nothing remembers them,
and tomorrow's box 1 is another box 1. `{labelNumber:D2}` pads to `01`. Both work in a
barcode's data and a `when` too. The Design screen, test prints and the preflight show 999
of 999, the longest there is, so what fits there fits any
([At the station](station.md#numbered-labels-d41)). A Gumption from before this prints
neither number and says nothing, so update every station of a shared site first.

**Bold within a text element.** `<b>` and `</b>` in an element's text print what is between
them in its **bold face** (`boldFace`, named as `face` is, usually the same family at weight
Bold with its own file), such as a warning's signal word: `<b>CA WARNING:</b> {warning}`.
A run opens and closes on one line. Only the design's text is read for runs: a field's
value prints as it is, inside a run or outside one, so nothing in an item list or a facts
source makes text bold or has to be written for a label that might. A run with no bold
face is warned of as the design loads, and a label that prints it is refused (D21). A box
around a warning is a box element in the same place, with the same `when`.

A mistake in a design is refused, never thrown: a font with no lowercase "o" to
measure, an image Gumption cannot read, a format that cannot write the product's value.
The element says why, and the label does not print, as with any element refused; the
rest of the screen goes on working, and the checks name what they can as the design loads.

The **Design** screen writes these files; they can also be written by hand. Every length
carries its unit (`"85diu"`, `"0.885in"`, `"8pt"`, `"2mm"`) and keeps it on save; a
bare number is refused, because 8 pt and 8 DIU differ by a third. What is not a design
is a station's ([Stations](sites-and-stations.md#stations)), including its printer's **calibration per
stock**, since different stocks sit differently in one printer, or the site's, in
`gumption.jsonc`. Resolution and print width are per printer. The one thing no file can
do is set regulated text below the 1/16" floor.

## A price in the barcode (D31)

A register can read what a package costs from its barcode, as it does from a deli scale's
label. The barcode is a UPC-A or an EAN-13 whose digits are a 2, the item's code and the
price. The design's **Data** writes them, and `{barcodePrice}` is the price, in cents:

| The register's guide says | Data | $9.16 of item 12345 |
|---|---|---|
| UPC-A, 4 price digits and a price check digit (2IIIIIVPPPPC) | `2{itemNumber:D5}{barcodePrice:check 4}` | 2 12345 1 0916 |
| UPC-A, 5 price digits (2IIIIIPPPPPC) | `2{itemNumber:D5}{barcodePrice:5}` | 2 12345 00916 |
| UPC-A, 4 price digits after a digit it ignores | `2{itemNumber:D5}0{barcodePrice:4}` | 2 12345 0 0916 |
| EAN-13, 5 price digits (02IIIIIPPPPPC or 20IIIIIPPPPPC) | `02{itemNumber:D5}{barcodePrice:5}` | 02 12345 00916 |

**Ask whoever supports the register which it reads, and scan a cheap package and a dear one
before any go on sale.** Registers differ, and one set for another layout charges another
price from the same bars. So the number of digits has no default, and a design without it
does not load.

- **The item's code** is whatever field the register knows the item by. `:D5` fills it to
  five digits. One already six digits long and starting with 2 goes in whole:
  `{itemNumber}{barcodePrice:check 4}`.
- **The price** is a weighed package's total
  ([Product data](product-data.md#packages-weighed-as-they-are-packed-d30)), or the
  product's `price` when that is for the package.
- **The last digit**, the C, is added. `{barcodeDigits}` in a text element prints the whole
  number, for a cashier to key when a label will not scan. GS1's standard has it under the
  bars.
- **The size** matters as for any barcode a register scans ([below](#a-barcodes-size-d34)).

A label is refused, saying why, when its price has more digits than the barcode, when the
item's code does not fit, and when nothing says what the package costs. Four digits stop at
$99.99: for a dearer package, choose a design with five, if the register reads both, or one
with no price in its barcode, for the cashier to key.

**The register charges the price printed**, so a label packed before a price changed still
rings up at the old one. A design with a price in its barcode is a package's label, not a
[shelf tag](station.md#tags-for-changed-prices-d29), and **Changed prices** does not list it.

A Gumption from before this refuses these barcodes.

## A barcode's size (D34)

A printer prints whole dots, so a narrow bar is rarely exactly what the design asks: 0.013
in is 3 dots at 203 dpi, 0.0148 in, and 4 at 300 dpi, 0.0133 in. The Design screen says
under **Narrow bar** what it comes to on the printer of the station previewed. A new barcode
starts at 0.01 in.

A UPC-A or an EAN-13 is for a register, and GS1's standard says what size one needs:

| | From a label printer |
|---|---|
| Narrow bar | 0.0098 to 0.026 in; 0.013 in is the size it was made for |
| Bars' height | 0.72 in, and more for wider bars: 0.9 in at 0.013 in |
| Width, with the clear space beside the bars | 1.18 in, and more for wider bars |

The Design screen says when one is under these, and what to set, beneath the barcode's
settings and under **Validation**; so does the preflight tool, once for each design. **The
label still prints.** It is a standard and not a law, and a barcode below it may scan, more
slowly or only one way round. So scan one at the register before relying on it.

Gumption looks only at the element's own box. Text or a line that reaches into the clear
space beside the bars is not seen. Nothing is said of the size of a Code 39, a Code 128, a
QR Code or a plain Data Matrix: a register may read one, but GS1's table for registers has
no size for them. A case's barcode has a table of its own, below.

## A barcode on a small jar or a tube (D89)

Bars that go around a tight curve cannot all face the scanner. Turned, they go along the jar,
and the curve only makes them look shorter. **Rotate**, in the barcode's settings on the Design
screen, turns one 90 or 270 degrees clockwise, and its element with it. In a design's file it is
`"rotate": 90`, and the element's `width` and `height` stay the label's: how tall the bars are is
then the `width`.

GS1's standard says when a UPC-A or an EAN-13 has to be turned, by how far across the jar is:

| Across | With the bars around it |
|---|---|
| 1.77 in or less | No size is small enough: turn it |
| 1.97 in | A narrow bar of 0.0108 in at most |
| 2.36 in | 0.013 in at most |
| 4.72 in and over | 0.026 in, the most there is |

**A label printer prints a turned barcode less sharply**, since its bars lie across the way the
label moves. Print slower or less dark, or give it a wider narrow bar, and scan a few from the
printer before relying on it. A QR Code or a Data Matrix reads the same any way up.

On a case GS1 wants the bars upright as it stands, so a label with a turned GS1-128 is put on
sideways.

Text turns the same way. Regulated text does not, nor does a picture, a box or a Nutrition Facts
panel: one given a `rotate` in its file prints upright, with a warning.

## A barcode for a case (D35)

A distributor or a store's warehouse scans a case for what it is, its lot, its date and its
weight, all from one barcode. GS1 gives each kind a number, written in parentheses. Choose
**GS1-128**, the long one, or **GS1 DataMatrix**, a small square, whichever the customer
takes, and write the **Data** with a line for each:

```
(01){gtin}
(13){packDate:yyMMdd}
(3202){packageWeight}
(10){ask:Lot code}
```

| | Kind | Data |
|---|---|---|
| `(01)` | the item number, or GTIN | A column of the list, here `gtin`. One of 8, 12 or 13 digits is filled out to 14. Its last digit must be the right check digit |
| `(13)` | the day packed | `{packDate:yyMMdd}` |
| `(15)`, `(17)` | best by, use by | `{bestBy:yyMMdd}` |
| `(10)` | the lot | A column, `{ask:Lot code}` or `{packDate:yyjjj}`. Up to 20 letters, digits and marks, no spaces |
| `(3202)` | net weight in pounds, 2 decimals | `{packageWeight}`, what staff enter for a [weighed package](product-data.md#packages-weighed-as-they-are-packed-d30). Its last digit is the decimals: `(3201)` holds one |
| `(37)`, `(02)`, `(00)` | a pallet's count, contents and number | Columns, or `{ask:…}` |

**Any of GS1's numbers works**: Gumption holds GS1's own list of them. The parentheses are
not in the barcode, nor is a decimal point.

- **A case has a GTIN of its own**, not the one on the package inside. It comes from the
  business's GS1 company prefix; Gumption makes none up.
- **A line is left out** for a product with nothing to put there, except the item number,
  without which the label is refused. Two on one line are both needed.
- **A price** in one, such as `(3922){totalPrice}`, is in dollars whether or not it has a
  point: 12 is $12.00.
- **Print the same in words** beside it, for someone to key when it will not scan: a text
  element with `{gs1Text}`, or `{gs1Text:01 13}` for only those. No field breaks across
  lines.

A label is refused, saying why, when a value is not what GS1 allows there: a wrong check
digit, a date that is not one, too long a lot, a space in it, more decimals than the number
says. So is a GS1-128 of more than 48 characters or 6.5 in. Not checked: whether a country's
or a currency's code is a real one, and whether the GTIN is yours.

**The size.** GS1 asks for these on a case, as advice, as for a register's:

| | GS1-128 | GS1 DataMatrix |
|---|---|---|
| Narrow bar, or square | 0.0195 to 0.04 in: `0.02in` | 0.0292 in on a case, 0.015 in at a register |
| Bars' height | 1.25 in | |
| On a case too small for it | 0.0098 in, and 0.5 in tall | |

That is long: a GTIN alone takes 3 in, and with a date and a lot of six characters 5.6 in.
On a 4 in label put the GTIN in one barcode and the rest in another, as GS1 allows, or ask
the customer what size they take. The Design screen says when a barcode is under GS1's size,
when nothing prints it in words, and when GS1 wants another field with one, as a lot wants a
GTIN.

**Before the first shipment, send the customer a printed sample**: many have rules of their
own, and will scan one. At a register, a GS1 DataMatrix goes beside the UPC, not in its
place.

## The Design screen

Designs are changed where they are printed (D6). **Design** in the
station's menu, behind the same PIN as Settings, opens it on the design and product
on screen. A computer set up to design labels ([Installing](installing.md)) opens on it, on
the site's first or default station's design, and asks for the PIN too if that computer has
one; `Gumption.exe --design` does the same on any computer. There, **Set up** changes what
the computer is for, where its designs come from, its printer and its PIN, and the screen
fetches the designs published last each time it opens, or on **Reload**, since no station is
running to do it. If that computer's settings are lost
([Settings](station.md#settings)), the screen opens nothing and says so, and **Set up** asks
for them again. **Preview for station** draws the label for any station in the
configuration: its products, its values such as the packer line, and its printer's dpi;
**Stations...** beside it changes the stations ([Stations](sites-and-stations.md#stations)).
This machine's station is drawn as it prints, with its own Settings' printer, and a
product file of its own if an earlier Gumption's Settings named one; another station's
Settings are on that computer, so its preview takes the
configuration's. **Test print** sends one label of the design as it stands, saved or
not, as this machine's station: its printer and alignment, its values, and the product
chosen for the preview, whichever station that is for. It refuses one that does not fit
at a legal size, and the print log marks it a design test print. The screen says
where Save goes: this computer's designs, or a publish of the designs changed to every
station that follows a shared site. Its title is marked, and Save highlighted, only
while saving would change a design's or a station's file: tapping an element or a field,
or a change undone by hand, leaves nothing unsaved. Each design and stock is a file
named for its id, so Save refuses two of one name, whatever their case, and never writes
over a file it is not replacing; a design renamed, or deleted and its name given to
another, keeps its file.
Save refuses a design no station could load, names the element and brings it up: the
station reads what Save writes, and one such design would stop every label (D69). On a
shared site the change is kept on this computer instead, and not published until it is
put right.
**Undo**, over the label, takes back the last change to a design or a stock, and the one
before it, as far back as when the designs were opened; **Redo** does it again. Each says
what it would do when the pointer rests on it, and the status line says what it did. A drag
is one change, and so is an arrow held down. A change undone in another design brings that
design up. Saving does not end it: a change already saved or published can be undone, and
stations print what was saved until it is saved again. A deleted design comes back, with
its file at the next save. At a desk they are Ctrl+Z and Ctrl+Y; a field first takes back
what is being typed in it. Changes to stations are not undone, nor anything from before
**Reload** or before designs someone else published were opened in their place.
**Earlier versions...**, on the Design tab, goes further back (D44): each version of a
design, when it began to be so, and the label as it would print now with the product in
the preview. On a shared site they are what was published, by whom, from the first publish
on; **Look further back** reads ten more publishes. On a site of this computer's own they
are what each save replaced, kept from this version of Gumption on in `.history` in the
design folder. **Restore this version** puts that one design back, and leaves the others as
they are. It is a change like any other: look at it, undo it, or save it, and stations print
it only once it is saved. A deleted design is in the list too, and so is a renamed one,
under the id it had. Stocks and stations have no earlier versions here.
An element that is not finished, such as text with no font or size, is refused by name in the
element list, with what to give it, and the rest of the label is still shown (D68). So is one
no station would load, such as an element that runs off the label.
**Checks** judges a design by every product of the station chosen for the preview (D58).
**Check every product against this design** counts the labels that print, need a look and
cannot print, then gives each reason once, with how many products it is said of: what stops
a label first, then what is worth a look in one that prints. A reason opens to the rule and
to its products, up to 100 of them, and a tap on one shows its label, with the element at
fault chosen. A label that cannot print is under what stops it alone, so check again once
that is mended. Changing the design, its stock or the station afterwards is said above the
list, until it is checked again.
**Room for every product**, below the reasons, says how large an element must be to fit the
products (D67): its size now, how many fit, and the size that would fit 90%, 95% and all of
them, measured for each product as it would print, at the smallest type the element may use.
For regulated text that is the legal floor. Typed in as the element's height, the size is
enough. An element that fits everything says the most that any product needs. One that is the
same on every label, or a line that does not wrap, is listed only when it is too small.
Choosing one shows the product that needs the most. Use it before ordering stock: a size
that fits nearly all, with a second design for the few with long lists, can be worth more
than one that fits everything. Each element is measured alone, so two that fit 95% can leave
out different products; the count at the top is of whole labels.
Last is **Validation**: what is wrong in the files themselves, whatever the product, kept up
as they are changed.
An element's font family is found as it is typed: the list under the field narrows to
the families with every word typed in their names, "sans" or "cond" anywhere in them,
the best match first and marked. A tap chooses one, and so does Enter, the one marked;
with none found, Enter keeps the name as typed, and leaving the field always does, for a
font a station has that this computer lacks. Nothing typed on the way changes the design.

**Fonts from** says whose font it is: **Gumption**'s own, **This setup**'s, or **Windows**',
which differ between computers. To print in a font of the business's own on every computer
(D49), choose **This setup**, then **Add a font...** and pick its file (`.ttf`, `.otf` or
`.ttc`); a bold is usually a file of its own, and is added too. Gumption shows what the font
says of being copied and asks before it adds it. **Only the business can say that its licence
covers every computer the setup goes to**, and a setup published at a public web address gives
the font to anyone. The files are in `fonts` in the setup's folder; one no design uses is
taken away by deleting it there.

**Bold**, under an element's text, puts the words selected in a bold run, or takes them
out of one; with nothing selected it puts in an empty run to type into. Text with a run
shows a **Bold face** section: **Set the bold face** takes the face above at weight Bold,
for the designer to change with the same fields as the face, and the section says while a
run has no face to print in, or a face has no run to print.
**Nutrition**, beside *Add*, adds a [panel](#a-nutrition-facts-panel) 3 x 5.5 in,
or as much of that as the label has, reading `facts.panel`, in Gumption's own face and its bold, for
the designer to change: a panel always prints bold, so its bold face comes with it. It
has no graphics until **Bars, hairlines and box** names them, and says so: the law sets
no thickness for them. The preview draws the panel of the product chosen for it; the
stand-in drawn while none is chosen has no panel, so a test print never carries figures
no one wrote.
At a desk, the arrow keys move the selected element 1/96 in, or ten with Shift, and
Delete deletes it, unless a field or a list has the keyboard; a press on an element
gives the keyboard to the label. In a field the keys are the field's, and in a list they
move through the list: Down in Elements goes to the next element, and Delete there
deletes the one selected.
The label is the station's preview, in its printer's dots: smoothed while it is shrunk
to fit the screen, so small text and a barcode's bars stay whole, and drawn dot for dot
once zoomed in to a screen pixel a dot or more. **Fit** puts the whole label in view and
keeps it there as the window changes size, as when its screen is turned on its side;
once **+** or **−** has zoomed it, the zoom stays until Fit is tapped again.
The station the screen was opened from reloads when it closes. On a desk monitor its panels sit beside the label; below 1200 px wide they slide
over it, one at a time. While the on-screen keyboard is up, its Hide key takes the place
of the panel's Keyboard button; on a screen too short to show a field above it, as at
800 x 552, the toolbar and the status line step aside too, until Hide brings them back.

## Ingredients and allergens (D36)

Print both in one element, `Ingredients: {ingredients}` with `{allergens}` on the next line,
and they are one size and side by side, as the law asks of a "Contains" statement. Where they
are two elements:

- **The ingredients never print larger than the statement.** The law allows the statement no
  smaller a type, so Gumption fits the ingredients to no more than its size. Ingredients that
  cannot be that small, such as a fixed size, are refused, saying both sizes.
- **Put the statement right after the ingredients, or beside them.** Gumption does not check
  where it is.

The element that prints the ingredients is refused for a product with none recorded, until it
has them or says that it needs none ([Ingredients](product-data.md#ingredients-d66)). A
condition on the element, such as `"when": "{ingredients}"`, does not let one through.

## A Proposition 65 warning (D37)

California sets words for this warning on a food's label, and a warning in those words is
one the state accepts. Whether a food needs one, and for which chemical, is the business's to
find out: Gumption does not say. To print one:

1. Add a text element of its own: `<b>WARNING:</b> {warnings}`, with a bold face, and "CA
   WARNING:" or "CALIFORNIA WARNING:" if you like. If products have other warnings in that
   column, keep these in a column of their own.
2. Draw a box element round it, with an outline and nothing else inside.
3. In the product list, write the rest, such as "Cancer risk from exposure to lead. See
   www.P65Warnings.ca.gov/food."
4. Hide both for other products: give each the condition `{warnings}`.

The preflight puts a product to review when the opening is not in bold capitals, the words
are not California's for food, the warning is not alone in a box, or the short form prints
under 6 points. The long form begins "Consuming this product can expose you to". The label
still prints, since the law allows other wording, without the same protection. A warning that
is a picture is not read. If the label speaks another language too, so must the warning;
Gumption checks only the English.

**Acrylamide:** in May 2025 a federal court barred California from enforcing the warning
for acrylamide in food against the California Chamber of Commerce's members. Ask a lawyer
whether you still want one.

## Bioengineered food, and country of origin (D38)

Two federal rules ask some foods to say more. **Gumption does not check either**: both turn
on where an ingredient came from, which the supplier's papers say and a product list does
not. To print one, give it a column of its own in the product list, such as `bioengineered`
or `origin`, and a line of its own in the design, `{bioengineered}`. The line is left out for
a product with nothing there.

**Bioengineered food** (7 CFR 66). A store that packages a food itself is responsible for
its disclosure; for food that comes packaged, the maker is.
- The words are "Bioengineered food" where all of it is, or "Contains a bioengineered food
  ingredient", either in the plural. "GMO" and "genetically modified" are not the rule's
  words. USDA's symbol, unaltered, will do instead, in black and white too: add it as an
  image.
- It goes beside the packer's name and address, or on the front, easy to see and read.
- USDA's list has corn, soybeans, canola, sugarbeets, potatoes and more. Corn syrup or
  soybean oil may need no disclosure today where records show that refining left nothing to
  detect. A court has ended that exception, and disclosure by QR code or text message alone,
  from January 1, 2028. USDA is writing new rules, so look again before then.
- Restaurants, makers with under $2.5 million a year in receipts, and certified organic food
  are exempt.

**Country of origin** (7 CFR 65). Grocers large enough in fresh produce to come under the
Perishable Agricultural Commodities Act say where some foods are from.
- They include peanuts, pecans and macadamia nuts, fresh and frozen produce, and lamb, goat
  and chicken. Fish has a rule of its own, 7 CFR 60.
- Roasting, or mixing with another such food or one like chocolate, takes a food out of the
  rule. Raw pecans are in it, and roasted peanuts are not.
- "Product of USA", "Grown in Mexico" or the country alone will do, on the label or on a
  sign. For nuts and produce, a state will too.

## Statements from Larder (D84)

At a station that reads [Larder's file](product-data.md#from-larder-d84), a design prints what
the file has for the label. Every statement needs a place, or the label is refused, naming it.

| Field | Prints |
|---|---|
| `{name}` | the name approved for the label, and under it what must be beside it, such as "Artificially flavored" |
| `{claims}` | each claim the label may make, and under it what must be beside that |
| `{ingredients}` | the ingredients, without a heading: write "Ingredients: " before it |
| `{allergens}` | the "Contains" statement, and under it the advisory one |
| `{warnings}` | a statement that must be in a box by itself, such as a Proposition 65 warning |
| `{statement:storage}` | one statement, by its kind: here, how to keep the food |
| `{statements}` | every statement that the design gives no other place |

- **Put `{statements}` in every label.** A statement Larder adds later then has a place.
- **What must be in a box needs an element of its own,** with nothing else in its text, and a
  box drawn round it. Give both the condition `{warnings}`, and they are left out for a product
  without one. A statement that shares its element is refused.
- **Larder says which words open in bold,** and the element's **bold face** prints them. Do not
  write `<b>` for them in the design.
- **A condition can ask for one statement:** `{statement:storage}` is empty where the label has
  none, whichever field prints it.
- **Where a statement must go is checked, and marks the product to check:** right after the
  ingredients, on the front of the package, or beside the company's name and address. Gumption
  takes the label that prints the net quantity for the front.

The Design screen offers `{statements}` and `{claims}` where one of the setup's stations reads
Larder's file. At any other station both are empty.

## How tall the net weight is (D79)

The bigger the front of the package, the taller the letters of its net weight or count must
be. **Front of the package the label goes on**, on the Design screen's Design tab, takes its
size, and Gumption works out the height. The law calls that front the principal display panel,
and measures it as 21 CFR 101.1 says:

| | Give | In the design's file |
|---|---|---|
| **Flat**: a bag or a box | the front's width and height, a bag's seals included | `"packageFront": "6in x 9in"` |
| **Round**: a can, a jar or a tub | the distance around it, and the height of its body without the lid, shoulder and neck; 40% of the two multiplied counts | `"10in around x 4in"` |
| **By area**: any other shape | 40% of its whole surface, or all of a side that is plainly its front, such as the top of a round box | `"54 sq in"` or `"350 sq cm"` |

| Front | Letters at least (101.7(i)) |
|---|---|
| up to 5 sq in | 1/16 in |
| up to 25 sq in | 1/8 in |
| up to 100 sq in | 3/16 in |
| up to 400 sq in | 1/4 in |
| larger | 1/2 in |

- **It is the package that is measured, not the label**, however small the label is.
- **Where one design goes on several sizes, give the largest:** letters taller than a smaller
  package needs are allowed. Or give a product its own, in the field `packageFront`, written as
  above ([Product data](product-data.md#net-quantity)). A product's own takes the place of the
  design's, smaller or larger.
- **Where Larder's file has the item's front, that one counts** (D87). It may be smaller than
  the design's. If it is larger, past one of the sizes in the table, the label is refused,
  since the design is not for that package.
- **It sets the elements that print a net quantity and are regulated**, and no others. On a
  design with none it does nothing, and the configuration warns.
- **A label whose weight line has no room for its letters is refused**, and says which front
  asks for them. Beside an element's own **Min letter height**, the Element tab says what the
  front asks; a height given there can only raise it more.
- **Until a size is given, the letters are held only to 1/16 in**, and each product with a
  weight or a count is marked to check. The starter leaves it for each site to measure.

The starter's 4x6 product label has room for its weight on a front of up to 400 sq in. The line
is at the foot of the label, in its bottom 30%, with nothing beside it and space above: on a
front over 5 sq in the statement goes "within the bottom 30 percent of the area of the label
panel", set apart from what is printed above or below by the height of its lettering, and to
either side by twice the width of an N (101.7(f)). Where the label goes on the package is the
labeler's to decide.

## A Nutrition Facts panel

An element of type `nutritionFacts` draws a product's **finished** Nutrition Facts panel:
every word and figure as it prints, already rounded, in a product field the element names
([Product data](product-data.md#nutrition-facts)). What the panel says is decided where
it is made, by Larder or by the site; how it prints is Gumption's (D22):

```json
{ "id": "nutrition", "type": "nutritionFacts", "x": "0.2in", "y": "0.2in", "width": "2.6in", "height": "5.6in",
  "panel": "facts.panel", "panelGraphics": "fda-appendix-b",
  "face": { "family": "Noto Sans", "source": "gumption" },
  "boldFace": { "family": "Noto Sans", "weight": "Bold", "source": "gumption" } }
```

- **`panel`**: the product field holding the panel. A product without one is refused on the
  element; give the element a `when` such as `"{facts.panel}"` to leave it off products
  that need no panel. The starter's `nutrition-4x6`, a back label with the panel beside the
  name, ingredients and packer line, reads `panel`, a column of its made-up sample's item
  list, so it needs no facts table, and leaves the panel off the sample's gift box, which
  has none.
- **`face` and `boldFace`**: both required, and held to what a regulated element's face is
  held to. 101.9(d)(1)(ii) asks for a single type style, so the bold is the same type in
  its bold; another family is warned of.
- **`panelGraphics`**: the thickness of the bars, hairlines and box, which the law leaves
  to the labeler, so it has no default: the configuration warns while it is unset, and a
  label with the element is refused. `fda-appendix-b` is the one choice so far: Appendix B
  to Part 101's 7 and 3 point bars, 1/4 point hairlines and 1/2 point box, 2 points between
  type and rules (1 in the footnote), each in whole printer dots and at least one. Appendix
  B draws only the vertical display; the tabular displays' bars are drawn at 3 points, as
  101.9's tabular samples measure, and their columns an em apart; the lines between dual
  columns as the hairline is, as 101.9(e)'s samples measure.

A finished panel names its display (D22), and one from Larder prints in the display Gumption
chooses ([below](#which-layout-a-panel-from-larder-has-d85)). Gumption draws thirteen, every one
GS1 has a code for, and refuses any other:

| Display | Drawn as |
|---|---|
| `US_FDA_NFP_2020_STANDARD`, 101.9(d)(12) | the vertical panel: heading, servings and serving size, calories, the nutrients, the vitamins and minerals, the footnote |
| `US_FDA_NFP_2020_STANDARD_SIDE_BY_SIDE`, 101.9(d)(8) and (d)(12) | the vertical panel with its vitamins and minerals two to a line, as (d)(8) lists them "horizontally in two columns" and the side-by-side sample sets them: vitamin D and calcium on the first line, iron and potassium on the second, each pair's first set left and its second set right, a daily value after its amount, and a bullet between them at the same place on every line. One left over goes alone on the last line. About 0.4" shorter than the vertical panel |
| `US_FDA_NFP_2020_STANDARD_VOLUNTARY_ELEMENTS`, 101.9(d)(12); `_STANDARD_INFANTS_TO_12_MONTHS`, (j)(5)(ii); `_STANDARD_CHILDREN_1_3_YEARS`, (j)(5)(iii) | the vertical panel, as their samples are: what differs is what the panel says, its voluntary nutrients, the daily values a panel for infants leaves out, or the children's "1,000 calories" footnote. A panel for infants has no footnote, as (j)(5)(ii)(A) says, and one that has one is refused |
| `US_FDA_NFP_2020_SIMPLIFIED`, 101.9(f) | the same, as its sample is: where there are no vitamins and minerals, a 3 point bar, not the 7, closes the nutrients |
| `US_FDA_NFP_2020_TABULAR`, 101.9(d)(11)(iii) | a block on the left with the heading on two lines, the servings, the serving size and the calories; the nutrients in two columns, each under its own headings; the vitamins and minerals on a line under both, a bullet between each |
| `US_FDA_NFP_2020_TABULAR_SMALL_PACKAGES`, 101.9(j)(13)(ii)(A)(1) | the same, with 9 point servings and a 14 point calories figure, as (d)(1)(iii) and (d)(3) allow it |
| `US_FDA_NFP_2020_LINEAR_SMALL_PACKAGES`, 101.9(j)(13)(ii)(A)(2) | one paragraph in the box, the parts in order: a comma after each and a period after the last, a daily value in parentheses after its amount, Added Sugars inside Total Sugars' parentheses. A part goes to the next line whole where it fits there, and breaks between its words only where it is wider than a line. Its sizes are the small tabular display's |
| `US_FDA_NFP_2020_DUAL_COLUMN`, 101.9(e)(6)(i) | the vertical panel with its figures in columns beside the names, per serving and per container, or per serving and per unit: each column's heading over its calories figure, then its Daily Value heading, then each line's amount set left and daily value set right, with a vertical line before each column. The bars and hairlines across the columns stop short of the lines, as the samples draw them. The columns are as wide as each other; a heading wraps to its column |
| `US_FDA_NFP_2020_DUAL_COLUMN_TWO_FORMS`, 101.9(e)(5) | the same, for two or more forms of the same food ("Per 1/4 cup dry mix", "Per baked portion"), combinations of food, units, or groups with daily values of their own |
| `US_FDA_NFP_2020_TABULAR_DUAL_COLUMN`, 101.9(e)(6)(ii) | the tabular display's block on the left, with "Calories" over each column's figure side by side, its basis ("per serving") under it and a line between them; the nutrients in two groups, each with the names and, for each column, its heading over the Daily Value heading, then each line's amount and daily value; after a bar, the vitamins and minerals in the same columns, shared between the groups; a line between the groups and none between a group's own columns, as the sample draws them; the footnote beneath, after a bar. Its sizes are the tabular display's |
| `US_FDA_NFP_2020_AGGREGATE`, 101.9(d)(13)(ii) | one panel for two or more foods in a package, such as a variety pack or a gift box of separately packed foods: on the left the vertical display's heading, servings, serving size, "Amount per serving" and "Calories", over the names; to their right a column for each food, its name beside the heading, set right and wrapped to the column, then its own servings and serving size where the panel gives them, on the panel's lines for them, its calories figure, its Daily Value heading, and each line's amount and daily value, with a vertical line before each column from the panel's top; after a bar the vitamins and minerals in the same columns, and the footnote beneath, across the panel. Its sizes are the vertical display's |

Each part's type is the size 101.9 sets for it in that display (in the vertical,
dual-column and aggregate displays, 10 point for the servings and serving size, 16 and 22
for the calories; in the tabular, 9 for the serving size and 10 for "Calories"; in every
display 8 for the nutrients, the vitamins and minerals and a "Not a significant source"
statement, and 6 for the small print), raised to the face's 1/16" floor where that is
larger, as all required type is, and rounded up to whole dots. So the small print comes
out larger than FDA's samples: 8.16 point in Noto Sans at 203 dpi. 101.9 sets no size for
the foods' names in an aggregate display, so they print at the floor alone. The heading is
no smaller than anything but the calories figure; in the vertical display it is set the
panel's full width unless the panel would then not fit, and in the tabular as wide as its
block unless that makes the block the tallest part. Bold is what 101.9(d)(1)(iv) lists:
the headings, the serving size, the calories, the nutrients that are not indented, and
their percent Daily Values; "per serving" under "Calories", as the tabular samples set it;
and the dual columns' headings, which stand where (d)(4) puts "Amount per serving" and
take its 6 point. The linear sample sets "Amount per serving" and the percent Daily Values
regular; (d)(1)(iv) says they shall be bold, so Gumption sets them bold there too. The
aggregate sample sets each food's weight regular; (d)(3)(ii) says the serving size shall
be bold, so it is, and the foods' names, which (d)(1)(iv) does not list, are regular.

In the vertical display, a "Not a significant source" statement and the footnote print
under the bar that closes the nutrients, a hairline between them, as the simplified
format's sample sets them; the calories per gram follow after a hairline, wrapping as the
sample with voluntary provisions wraps them, or in columns where the panel gives them a
line each: the names, and the figures beside them.

In a tabular display the footnote goes to the
right of the nutrients, as the sample of 101.9(d)(11)(iii) sets it, or beneath the
vitamins and minerals after a bar, as (d)(9) puts it: whichever leaves the panel shorter.
(d)(11)(i) and (ii), which move a vertical display's footnote to its right, set it off
with a line; the tabular sample has none, and Gumption draws none. The tabular dual
columns' footnote goes beneath, as their sample sets it, after the bar the other displays
draw before it: (d)(9) asks for a bar, though the sample's line there is drawn as its
hairlines are. The aggregate display's footnote goes beneath the vitamins and minerals
too, after a bar, as (d)(9) places it; its sample sets it beside them, in the room the
names leave. In the linear display the statement, the footnote and the calories per gram
each start a line of their own after the paragraph.

The panel is drawn from the element's top, the element's width, and as tall as it needs;
one that does not fit is refused, and says the height or width it needs. In the vertical
display a nutrient's line too wide for the panel wraps, as the sample with voluntary
provisions wraps "Folate 200mcg DFE (120mcg folic acid)": its daily value on the first
line, the rest one indent further in with no hairline between, and a parenthesis kept on
one line where it fits; one with a word too wide for its line is refused. Type at the
1/16" floor takes room. Measured on 2026-12-23, the side-by-side, dual-column and
aggregate displays on 2026-12-24, with the tests' made-up panel, which lists every
nutrient the standard display requires (in the aggregate, for three foods), at 203 dpi (at
300 the widths are within 0.1"); the widths are the element's, box and all:

| Display, face | Narrowest | Its height | Wider |
|---|---|---|---|
| Standard, Noto Sans | 2.2" | 5.4" | 5.3" tall at 2.6" |
| Standard, Arial | 2.0" | 5.2" | 5.1" tall at 2.6" |
| Side by side, the sample's "Vit. D" and "Potas.", Noto Sans | 2.2" | 5.0" | 4.9" tall at 2.6" |
| Side by side, the same, Arial | 2.0" | 4.8" | 4.7" tall at 2.6" |
| Tabular, Noto Sans, with the footnote | 5.4" | 2.2" | 1.9" tall at 6.4" |
| Tabular, Arial, with the footnote | 5.3" | 2.1" | 1.6" tall at 6.4" |
| Tabular, Arial Narrow, FDA's abbreviations, with the footnote | 4.4" | 2.2" | 2.0" tall at 4.9" |
| Tabular for small packages, Arial Narrow, the abbreviations, no footnote | 4.3" | 1.7" | 1.5" tall at 4.9" |
| Linear, Arial, the abbreviations | under 1" | 4.6" at 1" | 2.4" tall at 2", 1.8" at 3", 1.2" at 4" |
| Linear, Arial Narrow, the abbreviations | under 1" | 3.7" at 1" | 2.3" tall at 2", 1.4" at 3", 1.1" at 4" |
| Dual columns, per serving and per container, Noto Sans | 2.9" | 5.5" | 5.3" tall at 3.5" |
| Dual columns, Arial | 2.8" | 5.2" | 5.2" tall at 3", 5.1" at 3.5" |
| Dual columns, Arial Narrow | 2.5" | 5.4" | 5.2" tall at 3" |
| Tabular dual columns, Noto Sans, with the footnote | 7.6" | 2.4" | |
| Tabular dual columns, Arial, with the footnote | 7.4" | 2.3" | |
| Tabular dual columns, Arial Narrow, with the footnote | 6.6" | 2.3" | 2.3" tall at 7" |
| Aggregate, three foods, Noto Sans | 4.0" | 5.0" | 4.8" tall at 5.5" |
| Aggregate, three foods, Arial | 3.9" | 4.8" | 4.7" tall at 4.6" |
| Aggregate, three foods, Arial Narrow | 3.3" | 4.9" | 4.7" tall at 4.6" |

A narrower face, such as Arial Narrow (family `Arial`, `"stretch": "Condensed"`), and the
abbreviations 101.9(j)(13)(ii)(B) allows ("Total Carb.", "Incl. 2g Added Sugars"), written
into the panel, bring a tabular panel under 5 inches wide; none measured fits in 4. A
linear panel wraps to any width its widest word fits, and in Arial takes about 5 square
inches from 2" to 4" wide; 101.9(j)(13)(ii)(A) allows it "only if the label will not
accommodate a tabular display". Dual columns take about 0.8" more width than one column,
and about the same height; in the tabular display, about 2" more. Side by side, "Vitamin D"
and "Potassium" written out make the pairs the panel's widest lines, 2.45" in Arial. An aggregate panel of
three foods is about as tall as one column and needs 3.9" of width in Arial, 3.3" in
Arial Narrow and 4.0" in Noto Sans: on a label 4" wide, all of it or more.

### Which layout a panel from Larder has (D85)

Larder's file has a panel's words and figures, and no layout. Gumption prints it in the first
layout that the package may have and the element has room for:

1. **Upright:** the standard vertical display, or dual columns where the panel has two; then
   side by side. Any package may have these.
2. **On its side:** the tabular display, where the package has no room for an upright panel.
3. **For a small package:** the small tabular display, then the linear one, where less than 12
   sq in of the package can carry labeling, or where 40 sq in or less can and neither of the
   others fits it. A column for the whole container, or for one unit, is left off.

Short forms, such as "Total Carb.", print only where the full words do not fit and the law
allows them: on a package with 40 sq in or less, and a few on the side-by-side and dual-column
displays.

**Most designs need nothing more.** Where the panel prints upright, there is nothing to
measure. For a package too short or too small for that, measure **the package, not the label**,
and give it on the Design screen's Design tab:

| | Give | In the design's file |
|---|---|---|
| **Package space width** and **height** | the package's largest smooth side that a panel could go on, as the package stands, without seals, folds and seams | `"panelSpace": "9in x 2.5in"` |
| **Surface of a small package that can carry labeling** | every side that a label could go on and a shopper sees, added up. Leave out seals and folds, clear windows, lids, necks and shoulders, and the bottom of a can or a jar | `"packageSurface": "36 sq in"` or `"230 sq cm"` |

- **Where one design goes on several packages, give the largest,** which allows the least. Or
  give a product its own, in fields of the same names ([Product
  data](product-data.md#from-larder-d84)).
- **An item whose surface is measured in Larder needs none here** (D87), and goes by that one.
  The space for a panel is given here alone.
- **Until they are given, a panel prints upright or not at all.** The refusal says how much
  room it needs, and what to measure if the package has none.
- **How much room is enough is judged with the panel itself,** in the design's faces, down to
  potassium. That is about 4.1 in in Arial. The law speaks of "approximately 3 in", so a
  package with between 3 and 4 in is a case to look at: leave the space empty to keep its panel
  upright.
- **A linear panel is marked to check** where the label is large enough for a tabular one. Make
  the element larger if the rest of the label leaves room.
- **A food that needs no panel prints without one,** and the element needs no condition for it.
  A small package then has to say where to ask for the figures. Larder has those words, and
  they print with its other statements, or at `{statement:nutrition_contact}`.

On the Element tab, a panel's element says which layout the product shown prints in.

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
fallback face, since a different face is a different floor. A regulated element with bold
runs is held to both faces: each face's floor is found for its own letters, and the
element is fitted from the higher. A regulated face must be the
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
whatever fonts it has. A face with `"source": "site"` takes one of the setup's own fonts
(D49, below), and a face without a source is Windows'. A zone's minimum can be
*raised*, by its `minLetterHeight` or by the product field its `minLetterHeightField` names,
and a net quantity's is raised by the size of its package
([above](#how-tall-the-net-weight-is-d79)).
