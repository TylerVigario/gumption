# Product data

A station reads its products through two adapters: an **item source** (codes, names,
prices) and a **facts source** (statements, and which product each code is). The items
come from a file (CSV, text separated by tabs, semicolons or pipes, or an Excel workbook)
or from a database; the facts from CSV, a workbook, or the file that **Larder**, a program for
keeping what a business knows of its foods, makes for a store
([From Larder](#from-larder-d84)).

The item list's `columns` maps the fields a design uses to the list's columns; `"a|b"`
takes the first that is not empty.

Filters leave out rows the counter should never see. Each names a column and a regular
expression for its value, and a row is read when it matches every `include`, at least one
`includeAny` where there are any, and no `exclude`:

```jsonc
// every row read is current, is bagged or a gift, and is not old stock
"include": { "status": "^1 " },
"includeAny": { "dept": "^(?:Bagged)$", "category": "^(?:Gifts)$" },
"exclude": { "name": "^Old " }
```

Stations sets all three, each filter marked **Must match**, **This or another** or **Leave
out**, choosing from the values its column has in the list. It writes them as a pattern
matching exactly them, such as `^(?:Bagged|Gifts)$`; a column of more than 40 values takes
a pattern typed. Under the filters, a sentence says which rows they read together, and how
many of the list's. A column has one filter of each kind, so a second on the same column
says so and is not kept.

`includeAny` is newer than 0.4.2. That Gumption, or one before it, passes over the setting
without a word and reads the rows it would have left out, and a save of the station there
takes it out of the file. Update every station that follows a shared site before
publishing one that uses it.

A site's patterns, in these filters, in the [rules](#rules-and-item-values) and in the
[facts'](#facts) `include` and `expect`, run on every station
that follows the site, so each runs in time proportional to the value it is matched
against (.NET's `NonBacktracking`), whoever published it. The default engine backtracks:
`^(a+)+$` took 2.8 s to fail on 26 characters, and more than five minutes on 41 (.NET 10,
measured). So what needs backtracking is refused when the configuration loads, naming
what in the pattern: a lookahead or lookbehind, a backreference, an atomic group, a
conditional, or a pattern too big to build, such as `(a{0,1000}){1000}`. To leave rows
out, match what to keep. A match that passes a second is a failed read naming the pattern,
not a station held.

## Rules and item values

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
counts (`8 oz 4 ct`), a number with a comma, one in digits other than 0 to 9 (a
full-width `１２ oz`) or too large to read, a volume (`12 fl oz`), a unit the rule does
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

`itemValues` names a CSV or an Excel workbook of values given item by item, in the site's
folder so a shared site carries it: a column `itemNumber`, and one for each field it gives, such as
`fixedWeight` in ounces, `count` and `countAlone` (D19), `ingredients`, `noIngredientList`
([Ingredients](#ingredients-d66)), or `name`. Each station reads only the file it names, and
one item number can be a different product at another store, so give each station a file of
its own unless the stores' numbers mean the same products.
A value the file gives takes the place of the list's and of a rule's, for what the list
lacks or gets wrong: the weight or count of a product whose name has none, or the whole of
a name cut short. Where it gives a statement the law requires that a rule read
differently, the product is held until one of them is corrected.

**A list kept for something else can be read as it is** (D70), such as a shop's own list of
clean names and weights beside its register's. `itemValuesColumns` says which of its columns
gives what, the item number's among them, as `a|b` for the first that is not empty:

```jsonc
"itemValues": "our-list.csv",
"itemValuesColumns": { "itemNumber": "code", "name": "label name", "fixedWeight": "ounces" }
```

Then only those columns are read, so a price the list also has does not take the place of the
register's. Stations asks for them on List, under **Which column gives what**, by itself for a
file with no `itemNumber` column, and says which products the station reads are not in the
list. Once it has read the station's product list, it suggests the column that holds the same item numbers,
with how many of them it has (D71); press **Use** to take it. While which column holds the
item number is not chosen, or a column that gave a statement the law
requires is gone, every product is held. An earlier Gumption does not know this setting, and
holds every product for want of `itemNumber`: update every station that follows a shared site
before publishing it there.

In a workbook ([read as a list is](#from-an-excel-workbook)) with several sheets, Stations asks
for the **Sheet with the item values** (`"itemValuesSheet": "Values"`).

Item values in doubt hold products rather than let one print without its correction (D50):
- **every product**, while the file is missing or cannot be read, has no `itemNumber` column,
  or its sheet is not chosen; and while the item number cannot be read in a row that gives a
  statement the law requires;
- **one product**, whose regulated value there cannot be read, or whose item number is there
  with more or fewer zeros before it, as when Excel makes `001042` into `1042`.

Stations sets the filters, the rules and the item values, and shows every product of the
station's list as they read it: the held first, then those to check, each with the name
as the list has it and why. Its rules are cards in the order they run, the weight rule
among them. Each says what the rule does, its problems, and how many products it changed
on the list as read, with one of them before and after. **Edit** opens a card to set its
step's fields, **Move up** and **Move down** move it one place, and **Add a rule** adds
one of each step at the end. An extract or a lookup also asks whether failing holds the
product or keeps what was there; a replace or a trim always gives its value. The weight
rule's fields are set above the cards, where the weight's source is chosen.

The examples are cards below the rules. **Keep as an example**, in a product's row in
Review once it is opened, keeps the fields the rules read, as the list gives them, and
what the rules give the product now; **Add an example** adds one to set by hand. A card
the rules disagree with says each field that differs, and the station is not saved until
they agree. **Take what the rules give** puts what they give in the example's place, for
when the rules are right and the example is not: taken from rules that are wrong, it says
they are right. No example is checked, or kept, while a rule has a problem.

## From a database

A station whose `products` has `"kind": "odbc"` reads its item list
from a database, such as a register's back office, through ODBC and the driver the
database's maker provides, installed on the station. Stations, or the guided setup, sets
it up: choose *A database* under *Products come from*, give the connection and the query,
and press **Test**, which reads the list away from the screen and says how many items
came back, with which columns, and what is not right. The screen reads a station's
database once, when it first shows the station, and then only on Test or Reload, never on
an edit. It reads away from the window, which goes on answering (D46): the preview shows a
made-up product and says why until the list is read, or that it could not be. A list or a
facts table on another computer's share is read the same way. The preview and the column
choices show what was read. Its `odbc` section has:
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
  log. **Keep password**, under the field, keeps it at once, on this computer alone. One
  kept is shown as kept, with **Change password** and **Forget password**. One typed and
  not kept stays while another station is looked at, and closing asks about it (D61).
- **`query`**, one `SELECT` returning a row for each item. Its columns are the list's,
  mapped by `columns`, filtered and worked out by its rules as a file's are; name a worked-out one
  with `AS`. The configuration refuses a query that is not one statement that reads:
  connect as a database user that can only read all the same, since a check of the text
  is not a lock.
- **`timeoutSeconds`**, from 1 to 600, default 15: how long connecting, and then the
  query, may take. A driver may take longer to give up on a server that is not there: the
  SQL Server driver that comes with Windows took 22 s, set to 5 or to 15. A station starting
  or reloading with the database down says it is reading for that long, then prints from its
  copy.

**When the sign-in fails**, the station prints from its copy and says why above its status
bar, for as long as it lasts: the database refused the user name or password, this computer
keeps no password, or it cannot read the one it keeps, as in a settings file copied from
another computer. It says the time its products and prices are from, and **Password...**
beside it opens Stations where the password is entered. That a sign-in was refused is known
by the driver's SQLSTATE, class 28. A driver that reports it as anything else, as
PostgreSQL's does, is a database that cannot be read: the reason is in the preflight tool,
in the driver's words.

Values are written as the database holds them: a `money` price of 8.49 is `8.4900`,
which a design's price format prints as `8.49`. A file a computer's Settings named in an
earlier version is read in place of its database.

A station that cannot read its list, with no copy to print from, is not ready. It says why,
beside a button that opens Stations where the list is put right
([When nothing can print](station.md#when-nothing-can-print-d65)): the file's path, the
connection, or this computer's database password. **Test the product list** reads
the list as the panel stands, before it is saved, with the password as typed, and says when
that password is not kept yet. Test reads this computer's own station with this
computer's password; a login that fails without one is said to be tested on one of the
station's own computers.

## From an Excel workbook

The product list can be an Excel workbook, `.xlsx` or `.xlsm`, with no export to CSV
first (D32). Choose it as the list's file, in Stations or the guided setup; the station's
file then has `"kind": "excel"`. Excel need not be installed.

- **The sheet.** With one sheet that has anything on it, that is the list. With several,
  the panel asks for the **Sheet with the products** (`"sheet": "Items"`), and no product is
  read until it is chosen. A sheet renamed in Excel has to be chosen again.
- **The first row with anything in it names the columns.** Blank rows, and columns with no
  name, are left out. Hidden rows, and those a filter in Excel hides, are read: leave rows
  out with the station's [filters](#product-data).
- **Numbers read as Excel shows them**, without the currency sign, the thousands commas or
  the colour: a price stored as 7.989 and shown as $7.99 is `7.99`, and an item number shown
  as `001042` keeps its zeros. Text beside a number stays: `8.0 oz`.
- **Dates read as `2026-12-25`**, however Excel shows them. To print one another way,
  type it in a cell formatted as Text.
- **A formula reads as its result when the workbook was last saved.** One that follows
  another workbook, or today's date, is only as new as that save.

A cell that cannot be told is never read as empty or guessed. The data's problems name the
column, the first such cell and what to do, and a label that needs one is refused; the
other products print. These are:
- an error, such as `#N/A`, and a formula saved with no result;
- a number of more than 15 digits, whose last digits Excel has already made zeros;
- a number in the Scientific format, unless all its digits are plain. A code such as 12E4
  becomes 120000 as it is typed;
- a fraction, a number shown in thousands, and a format Gumption does not know;
- text struck through, all of it or a word: somebody crossed it out and left it to be seen,
  and the label would print it. Delete it, or take the strikethrough off. One that
  conditional formatting draws is not seen.

A product whose item number cannot be read is left out, and the problems say so. When
nothing in a column the station uses can be read, the list is not whole, and the station
prints from [its copy](#offline).

**Keep item numbers and barcodes as Text.** Format the column as Text before typing or
pasting into it: Excel drops the zeros a number begins with, and formatting afterwards does
not bring them back.

The station reads the workbook as last saved, also while someone has it open. One damaged,
or caught half-saved, is not taken, and the station prints from its copy. A workbook with a
password to open it, an older one (`.xls`), a binary one (`.xlsb`) and OpenDocument's
(`.ods`) are not read: save it as Excel Workbook (`.xlsx`). The facts table and its keys can
be in a workbook too ([Facts](#facts)), and so can the
[item values](#rules-and-item-values).

Gumption 0.4.2, and any before it, does not know `"kind": "excel"`. A station following a
shared site there keeps the setup it has, and says why, until it is updated.

## Separators and encodings

A text list's values are separated by commas unless `products.delimiter` names
`"tab"`, `"semicolon"` or `"pipe"`, for an export that separates them with one of those.
A quoted value may hold the separator, as in a CSV. The separator is never guessed from the file: one
whose header reads as one column holding another separator was read with the wrong one,
and says which it looks to have; like any list that is not whole, it does not replace
the station's copy. The facts table and its keys file are CSV.

A file is read as UTF-8 unless its source's `encoding` names another: `products.encoding`
for the item list, `products.facts.encoding` for the facts table and keys file. Many
registers export `"windows-1252"`. A workbook says its own encoding, and has no separator. A
byte-order mark in the file overrides the setting.
Bytes that are not text in the encoding are never guessed at. The data's problems name
their lines, and an element that would print one is refused.

## Net quantity

A product's `fixedWeight` and `count` also tell it from another size of the same in the
station's list ([The product list](station.md#the-product-list-d74)), so a name need not say
them. Products with the same name, weight and count are named in the data's problems.

`fixedWeightGrams` is computed from `fixedWeight` in ounces, rounded down so the label
never overstates the contents; FDA's rule allows a metric statement (21 CFR 101.7(p)), and
the packaging law asks for one except on foods packaged at the retail store level (15
U.S.C. 1453(a)(2), (a)(6)), so whether grams print is the design's, for the packages it is
used on.

The form is the design's; the law is Gumption's. A design prints the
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

A statement too wide for its line wraps between its parts and never inside one: each
amount stays on its line with its unit ("453 g", "1 1/2 LB", "6 PIECES"), and "NET WT" and
"NET CONTENTS" stay whole. So "NET WT 15.99 OZ (453 g)" wraps as "NET WT 15.99 OZ" and
"(453 g)", not as "NET WT 15.99 OZ (453" and "g)". Gumption writes the label's text with
no-break spaces there; the preflight and its messages quote the statement with ordinary
ones.

**Nothing is assumed.** A token that does not say what a package needs is refused,
naming the options; a word Gumption does not know is a configuration error; a token
with no letters is a configuration warning. A new design on the Design screen starts
with a bare `{netQuantity}`, so it asks for its form.

**How tall the statement is depends on the front of the package** (101.7(i), D79). The design
gives the size of the package its label goes on
([How tall the net weight is](designs.md#how-tall-the-net-weight-is-d79)). A product in another
package gives its own in **`packageFront`**: a column of the list, the item values or the
facts, written `6in x 9in`, `10in around x 4in` for a round package, or `54 sq in`. One that
cannot be read refuses the label, saying why. Where Larder's file has the item's front, that
one counts, and the two have to agree ([From Larder](#from-larder-d84)).

Six checks keep the statement honest:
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
- **A package whose front nobody has given** is reported, since its letters are then held only
  to 1/16 in, which is enough on a front of 5 sq in or less.
- **A count alone is refused** unless the product's `countAlone` is `yes`. It states the
  quantity only where it gives adequate information (101.7(c)), and a solid food's is in
  weight (101.7(a)); which products' counts are enough is the labeler's to judge, one by
  one, so nothing is assumed.

### Packages weighed as they are packed (D30)

A cheese cut to order or a tray of ribs has no weight until it is on the scale. Such a
product's list, or its item values, says so:

| Field | What |
|---|---|
| `weighed` | `yes`: staff type each package's net weight as its label is printed ([At the station](station.md#packages-weighed-as-they-are-packed-d30)). Its `fixedWeight`, if it has one, is not used |
| `pricePer` | `lb` when `price` is for a pound, `each` when it is for the package. Needed only where a design prints `{totalPrice}` or puts the price in a barcode |

`{netQuantity}` states the weight typed. For these products its token also says:
- `lb-decimal` for "NET WT 1.53 LB", which 101.7(j)(2) allows such a package, at 1 lb or
  under too; or `lb-oz` or `lb-fraction` to write it as a fixed weight is;
- `man-wt` to follow the weight with "MAN WT", the mark for a weight typed in, or
  `no-man-wt` for none. NIST Handbook 44 (2.20, S.1.12) has the mark on a label unless the
  package is a standard weight. Whether that reaches a program with no scale connected is
  not settled, so ask your weights and measures office. A token that says neither is refused
  for a weighed product.

`{totalPrice}` prints the price per pound times the weight, to the nearest cent, and a half
cent to the even one. It is empty, and its line drops out, for a product priced each or not
weighed. So "`${price:0.00}/LB`" and "`TOTAL ${totalPrice}`" give both prices. NIST
Handbook 130 (IV-A6.16), as states adopt it, has the net weight, the price per pound and the
total price on such a package when it is offered at retail, and the preflight reports a
design without them. For one priced `each` Gumption works out no price per pound, and does
not report it.

An element shown only `when` there is a `{fixedWeight}` hides for these products. Use a
design of their own, or drop the `when`. The preflight and the Design screen show the weight
as 0.00.

**A barcode can carry the price**, so that a register charges what the label says:
[Designs](designs.md#a-price-in-the-barcode-d31). A case's barcode can carry the weight:
[Designs](designs.md#a-barcode-for-a-case-d35).

## Best-by and use-by dates

A design's `{bestBy}` is the pack date plus the product's `shelfLifeDays`, a column of the
list or a value given in the item values. The pack date is the day the label prints, unless
the station lets staff choose another
([At the station](station.md#the-day-a-label-is-dated-d25)). How long a food keeps is the
labeler's to know: Gumption has no figure of its own.

- **A product with none** prints no such date, and the preflight says so for each. `0` says
  that the product takes no date, and nothing is reported.
- **A `shelfLifeDays` that is not a number of days**, such as `N/A`, refuses the label
  rather than leaving the date off with nothing said.
- **`dateException`** says what the product is where a state's law on the words beside the
  date ([Designs](designs.md), D24) treats it differently: the labeler's judgement, product
  by product, usually in the item values. Any other value is refused.

| `dateException` | California | New York |
|---|---|---|
| `too small` for the words | `BB` for quality, `UB` for safety | the same |
| `beverage` | `BB` for quality | no difference |
| `infant formula`, `beer`, `shellfish` | not checked | not checked |
| `eggs`, `dietary supplement` | not checked | no difference |
| `wine or spirits` | no difference | not checked |

What is too small, neither law says. Shellfish is left to its own rules, which either law
gives way to where they differ.

## Ingredients (D66)

A label that prints ingredients is **refused while its product has none recorded**. A blank
can mean that the product needs no list, or that nobody has written it down yet, and the
label would read the same either way. What refuses it says where the ingredients go: the
product list, the facts or the item values.

**A product that needs no ingredient list says so**: its `noIngredientList` is `yes`. An empty
gift tin is one. That can come from:

- a column of that name in the product list, or one that Stations maps to it under **Which
  column holds what**;
- the facts table, mapped the same way: `"noIngredientList": "facts.noIngredientList"`;
- the item values, for one product;
- a rule, for a kind of product:

```json
{ "step": "replace", "from": "dept", "where": { "dept": "^Gift tins$" },
  "pattern": "^.*$", "with": "yes", "into": "noIngredientList" }
```

- **Which products need none is the labeler's to say.** In the US, a packaged food made of
  two or more ingredients has to list them (21 U.S.C. 343(i)(2)). One of a single ingredient
  can list it too, and its allergens still have to be said (343(w)(1)).
- **Ingredients that are there always print**, whatever `noIngredientList` says.
- **A design that prints no ingredients is not refused**, such as a shelf tag. For goods that
  are not food, take the ingredients off the design.
- **A blank `allergens` is to review, and the label prints.** Many foods have none to say.

## Allergens (D36)

The `allergens` value is the statement as it prints, such as "Contains: Tree Nuts
(Almonds), Milk." Gumption reads it beside the ingredients, and the preflight puts a product
to review when:

- it names a group and not the kind, as "Contains: Tree Nuts" does: the law wants the nut,
  the fish or the shellfish by name;
- the ingredients name a major allergen the "Contains" statement does not. A statement names
  them all, or is left off where the ingredients name each;
- it names a nut FDA stopped counting in 2025, such as coconut;
- it names allergens and does not begin with "Contains", which the design may print instead;
- there is no statement, and an ingredient such as whey never says milk;
- the ingredients have an oil of peanuts, sesame or a tree nut, and the "Contains" statement
  does not name it (D47, below);
- the design prints the ingredients and not `{allergens}`.

These are for a person to look at: the label still prints, since meat and poultry are held to
USDA's rules and not these. **Nothing found does not mean nothing is wrong.** Gumption reads
words, and does not know what every ingredient is made of: it says nothing of butter, tahini
or an anchovy. Whoever writes the statement works from the recipe and the suppliers' sheets.

**Oils.** A highly refined oil is no allergen, and any other oil of an allergen is one. Most
ingredient lists do not say which theirs is, so "peanut oil" beside a "Contains" statement
without peanuts is a question for the supplier:

- it is highly refined, which is to say refined, bleached and deodorized: write "highly
  refined peanut oil" in the ingredients, and Gumption asks no more;
- it is not, or nobody can say: name peanuts in the statement.

An oil the list calls unrefined, cold-pressed, virgin or crude is taken for the allergen
without asking. Soybean oil is not asked about unless the list calls it one of those. With no
"Contains" statement, naming the oil in the ingredients is enough.

`warnings` is for any other statement, such as one about honey and infants. A design that
prints the ingredients and not a product's `{warnings}` is said too.

"May contain" and "made in a facility that" are not a "Contains" statement and are not
checked. **Give an advisory a sentence or a line of its own** (D83), as in "Contains: Almonds.
Bagged in a store that also packs peanuts." The statement ends at its full stop, and what
follows declares nothing. In the statement's own sentence, after a comma or in parentheses,
only the usual wordings are told apart from it.

## Facts

Statements kept in their own table — ingredients, allergens, warnings, one row per
product or per version of one — join in through `facts`. **Stations** sets it up, on List,
under **Product facts** (D82): choose the file, say which of its rows are in use, and say how
a product finds its facts, by a column of the product list or by a **linking file**, which is
what the screen calls `keys`. While no product has found any, it suggests the columns that
hold the same numbers. It says how many of the station's products have facts, and names some
that have none, and any with several rows in use, of which a label reads the first. Then
**Read them from the facts** maps the fields that nothing gives yet. In the station's file:

- **`table`** — the facts table; only rows whose `statusColumn` (default `status`) is
  `currentStatus` (default `current`) are used.
- **`keys`** — optional, columns `site,code,product`: which product each store's item
  code is, for stores that share a table. Where the file has other names for them,
  **`keysColumns`** says which is which, such as
  `{ "site": "Store", "code": "PLU", "product": "Recipe" }`; one left out has the name here.
  **`site`** names this station's store, as the
  file's `site` column does: a store, not a site in the sense of the whole configuration.
  A store uses its own rows and no other's (D20). Registers numbered apart reuse codes,
  so another store's row for the same code can be another product. A code the store does
  not list has no facts, and a row with no product says the code is no product here; each
  says so. **`fallbackSite`**, which lent another store's rows, is no longer used, and
  the configuration warns while it is set.
- **Rows from another store:** `Gumption.Preflight --station <id> --propose-keys <store>`
  writes `proposed-keys-<id>.csv`: for each of the station's codes its own rows do not
  list, the other store's row for it, in the keys file's columns, with both stores' names
  for the item in its `note` where the file has one. Check each is the same product: add
  those that are to the keys file as they are, and give each that is not a row of this
  store's own with no product.
- Or the item list carries the product id itself (`productColumn`, default `product`,
  matched by exact header). Where the list has that column it goes before the keys file; for
  a list whose `product` is something else, such as the name, `null` reads none.
- **The table's own columns can have any name.** `keyColumn` (default `product`) is the one
  that names the product, and the station's `columns` map the rest: `"ingredients": "facts.Made
  of"`. One that is mapped and not there is a fault, and the station prints from its copy.
- **`include`** drops facts rows; **`expect`** keeps them and flags the product when a
  column does not match — for a table that also holds rows meant for other uses.

**The table and the keys can each be a sheet of an Excel workbook** (D39), the product list's
or another. Name the workbook as the file, and the sheet where it has several:

```json
"facts": {
  "table": "products.xlsx", "sheet": "Facts",
  "keys": "products.xlsx", "keysSheet": "Keys",
  "site": "north"
}
```

Cells read as a product list's do ([From an Excel workbook](#from-an-excel-workbook)), and a
long statement is read whole, with its line breaks. For statements in particular:
- **Format the columns as Text.** Excel turns a serving of `1/4` into a date as it is typed.
- **Bold in a cell is not read.** The design has its own bold.
- **A row whose status cannot be read leaves its product with no facts**, though an older row
  is there: which of them is current is not known. So does one an `include` filter cannot
  read. The data's problems name the product.

To have somebody approve them before they print, see [Approval](#approval-d80-d81). Facts from
Larder come in a file of its own, with none of these settings: see
[From Larder](#from-larder-d84).

A product with no facts has no ingredients unless the item list or the item values give
them, so a label that prints ingredients is refused for it, saying how to link it (D20). So
is one linked to a facts row whose ingredients are blank, unless it says that it needs none
([Ingredients](#ingredients-d66)).

Facts columns are fields as `facts.<column>`. Every gap — no mapping, no current row,
a row with no product, a statement that came from the item list instead — is a line in the
preflight report, not a silent blank.

## Approval (D80, D81)

A station can ask that somebody has approved what a label says of a product. Map the `approval`
field to the column that says so, as any other field is mapped, on Stations or in the station's
file. It can be a column of the product list, of the facts table, or of the item values:

```json
"columns": {
  "ingredients": "facts.ingredients",
  "approval": "facts.approval", "approvalNote": "facts.approval_note"
}
```

With everything in one spreadsheet, and a name written where somebody has approved a row:

```json
"columns": {
  "ingredients": "Ingredients",
  "approval": "Approved by", "approvalNote": "Waiting for"
},
"approved": ".+"
```

A label that prints ingredients or another statement is then refused, saying why, unless the
row they come from is approved.

**What counts as approved** is asked on Stations once the column is chosen: the word
"approved", anything written, or other words, with a comma between them. In the station's file
it is `approved`, in `products`: a regular expression that the whole of the cell must match, in
capitals or not. To take nothing but dates, write the pattern there.

| `approved` | Counts |
|---|---|
| left out | the word `approved` |
| `"yes"`, `"true"` | that word; `"true"` takes a cell that says TRUE |
| `"AB\|CD"` | either of two people's initials |
| `"\\d{4}-\\d\\d-\\d\\d"` | a date written as `2027-01-31` |
| `".+"` | anything written |

- **Blank is never approved,** whatever the setting.
- **Use `".+"` only for a column that is filled in when a row is approved,** such as a name or
  a date. In a column of statuses it would take `rejected`, `no` and `waiting for Ann` as
  approvals.
- **`approvalNote`** is shown with the refusal, so that it says what is wrong.

**What is for approving** is a label's statements, wherever they are read from: `ingredients`,
`allergens`, `warnings`, `noIngredientList` and a Nutrition Facts panel. Of a facts table, so
is everything else the station takes from it. An element that prints only when one of these
says so is asked about too. A shelf tag with the list's name and price still prints.

**An approval is of the row it is in.** Ingredients given in the item values need an approval
in the item values, in a column `approval` or the one `itemValuesColumns` names. The facts'
approval does not cover them. To ask for approval in more than one place, name each:
`"approval": "facts.approval|Approved by"` reads the facts table's column for what comes from
the facts, and the list's for what comes from the list. A product with no facts has none
approved.

**Approve the rows before turning it on,** or every such label stops. Checks, on the Design
screen, then gathers what is left under one reason, with its products.

**It takes the place of no check.** What Gumption asks of a label's words, it asks of approved
ones too.

**Gumption does not see an approved row change,** and goes on printing it. So do not change
one:
- **Add a row for the new version,** with its approval blank. In a list with one row for a
  product, blank the approval as you change the row.
- **A new recipe waits beside the old one,** in a facts table. Give its row another status,
  such as `upcoming`, and the old row prints until the new one is approved and made `current`.
- **A correction does not wait.** Make its row `current` at once, and the old one not: the
  label stops until the correction is approved, since the old one is known to be wrong.

**0.8.0 and before do not ask,** and print. Update every station that follows a shared site
first.

## From Larder (D84)

Larder makes each store one file, whose name ends in `.json`: which product each item number
is, and for each recipe of a product the finished words of its label, approved or not. To
print from it:

1. On **Stations**, under List, open **Product facts** and choose the file.
2. Press **This station is at ...**, if it is the store the file is for. An item number can be
   another product at another store, so a file for any other store is refused.
3. In the designs, print what the file has
   ([Designs](designs.md#statements-from-larder-d84)).

In the station's file that is two settings, and no others of `facts` are used:

```json
"facts": { "table": "larder/north.json", "site": "north" }
```

- **The words are Larder's alone.** What the product list or the item values have as
  `ingredients`, `allergens`, `warnings` or `noIngredientList` is not used at the station. The
  price, size and barcode are still the list's, and so is the name on the screens and on a
  shelf tag. A label's name is Larder's. Choosing the file takes out the columns that read
  facts from a table, and the approval; choosing the table again before Stations is closed puts
  them back.
- **Each part waits for its own approval, and only where a design prints it:** the front, which
  is the name and the claims beside it, and the statements. A label that waits says why, in
  Larder's words.
- **A product that Larder has stopped does not print,** for as long as the file says so. Its
  shelf tag does not either, where Larder stops tags too and no recipe of it may be sold.
- **Where stock of two recipes may be on hand, staff say which they are packing**
  ([At the station](station.md#which-recipe-d84)). Gumption never picks one.
- **An item the file does not list** has no label. One the file has as no food, such as a gift
  card, prints on a design that says nothing of a food.
- **A rule nobody has answered**, such as whether a state asks for a warning, marks the product
  to check, and its label prints.
- **Its Nutrition Facts panels print in a layout that the package may have**
  ([Designs](designs.md#which-layout-a-panel-from-larder-has-d85)). Where packages differ, the
  list can say so of each product: `packageSurface`, such as `36 sq in`, and `panelSpace`, such
  as `9in x 2.5in`, each in place of the design's.
- **How big an item's package is can come from the file too** (D87), once somebody has measured
  it in Larder: its front, which sets how tall the net weight is, and how much of it can carry
  labeling. Larder's size counts before the product's own and the design's. If the product's
  own `packageFront` or `packageSurface` falls on the other side of one of the law's limits,
  the label is refused until one is corrected, since one of them is of another package. The
  limits are 5, 25, 100 and 400 sq in for the front, and 12 and 40 for the surface.
- **A panel is for one size of package.** Larder has one for each size that a food is packed
  in. Where the list's weight or count is another, the label is refused until one of the two is
  corrected. Where the list says neither, the product is marked to check.

The file is taken whole or not at all. One that is cut short, in another format or made before
the one the station has is not read, and the station prints from [its copy](#offline), saying
why. Where one product in it is not as the format has it, that product is held, and the others
print.

**The file has to be made again and again, changed or not.** It is as old as Larder's date in
it, however often it is read, and an old one may be missing a product stopped since. After a
day the counter says so, and after a week no label prints; Stations sets both times
([Offline](#offline)). One copied by hand ages the same way. One dated ahead of the station's
clock is taken, and the counter says to check that clock.

## Nutrition Facts

A Nutrition Facts element draws the panel in the product field it names, such as
`facts.panel` for a facts table's `panel` column ([Designs](designs.md#a-nutrition-facts-panel)).
The field holds the **finished** panel as JSON: every word and figure as it prints, already
rounded and worded, in the order it prints. Gumption never rounds, works out a percent Daily
Value or picks a word, so a panel prints exactly as whatever made it decided (D22). A site
writes them from its own figures, one per product or one shared by several. A station that
reads Larder's file needs none of this: its panels come [with the rest](#from-larder-d84).

```json
{
  "format": "gumption.nutrition-panel/1",
  "display": "US_FDA_NFP_2020_STANDARD",
  "heading": "Nutrition Facts",
  "servings": "About 6 servings per container",
  "servingSize": { "label": "Serving size", "amount": "1/4 cup (30g)" },
  "amountPerServing": "Amount per serving",
  "calories": { "label": "Calories", "amount": "170" },
  "dailyValueHeading": "% Daily Value*",
  "nutrients": [
    { "name": "Total Fat", "amount": "13g", "dailyValue": "17%" },
    { "name": "Saturated Fat", "amount": "1.5g", "dailyValue": "8%", "level": 1 },
    { "name": "Includes 0g Added Sugars", "dailyValue": "0%", "level": 2 },
    { "name": "Protein", "amount": "6g" }
  ],
  "vitaminsAndMinerals": [ { "name": "Vitamin D", "amount": "0mcg", "dailyValue": "0%" } ],
  "footnote": "*The % Daily Value (DV) tells you how much a nutrient in a serving of food contributes to a daily diet. 2,000 calories a day is used for general nutrition advice."
}
```

- **`format`**: `gumption.nutrition-panel/1`, the version of this shape. A panel in another is
  refused, as is a member this version does not know: it might be something the label
  would otherwise leave off in silence.
- **`display`**: which of FDA's displays the package may use, by GS1's code, decided with
  what the panel says, since it rests on the package's area, claims and exemptions.
  Gumption draws every display GS1 has a code for: `US_FDA_NFP_2020_STANDARD`,
  `_STANDARD_SIDE_BY_SIDE`, `_STANDARD_VOLUNTARY_ELEMENTS`,
  `_STANDARD_INFANTS_TO_12_MONTHS`, `_STANDARD_CHILDREN_1_3_YEARS`, `_SIMPLIFIED`,
  `_TABULAR`, `_TABULAR_SMALL_PACKAGES`, `_LINEAR_SMALL_PACKAGES`, `_DUAL_COLUMN`,
  `_DUAL_COLUMN_TWO_FORMS`, `_TABULAR_DUAL_COLUMN` and `_AGGREGATE`
  ([Designs](designs.md#a-nutrition-facts-panel)), and refuses any other.
- **The wording is the display's, and the panel's.** In a tabular display
  `amountPerServing` heads the nutrients' columns ("Amount/serving"), and `calories` has a
  **`basis`**, "per serving", printed under "Calories" as the tabular samples have it; a
  basis in another display is refused. The abbreviations 101.9(j)(13)(ii)(B) allows, such
  as "Total Carb." and "Incl. 2g Added Sugars", are written into the names, and they are
  often what lets a tabular panel fit. In the side-by-side display the vitamins and
  minerals print two to a line in the order the panel lists them, so vitamin D and calcium
  come first, as 101.9(d)(8) asks; "Vit. D" and "Potas." are allowed there too.
- **In the linear display** the panel's words are still its own and the punctuation
  between them is Gumption's, as the sample sets it: a comma after each part, parentheses
  round a daily value, a period at the end. So each `dailyValue` says what prints inside
  its parentheses ("4% DV"), the labels carry their own colons ("Serv. size:", "Amount per
  serving:", "Servings: 12"), and there is no `dailyValueHeading`, which is refused. A
  nutrient at `level` 2 prints in the parentheses of the one before it, "Total Sugars 2g
  (Incl. 2g Added Sugars, 4% DV)", so that one must be there and have no daily value of
  its own.
- **In a dual-column display** the panel lists its **`columns`** once, left to right, each
  with its `heading`, what its figures are per, and its `calories`, the figure alone; and
  each line has one of its **`values`** for each column, in the same order, in place of
  its own `amount` and `dailyValue`. "Calories" prints once, from `calories.label`, and the
  `dailyValueHeading` ("% DV*" in the samples) over each column. There is no
  `amountPerServing`, which is refused: the columns' headings stand in its place, as
  101.9(d)(4) allows. Added Sugars' name holds no amount ("Incl. Added Sugars"), since its
  amounts are in its values. A column with nothing on a line is `{}`; a line with fewer or
  more values than there are columns is refused. The columns come lined up, as they print:
  Gumption does not match one column's lines to another's. In the tabular dual columns
  each column's `calories` may have a `basis`, "per serving", printed under its figure as
  the sample has it; the panel's own `calories.basis` is refused there, and a column's is
  in any other display.

  ```json
  "calories": { "label": "Calories" },
  "columns": [
    { "heading": "Per serving", "calories": { "amount": "220" } },
    { "heading": "Per container", "calories": { "amount": "440" } }
  ],
  "dailyValueHeading": "% DV*",
  "nutrients": [
    { "name": "Total Fat", "values": [ { "amount": "5g", "dailyValue": "6%" }, { "amount": "10g", "dailyValue": "13%" } ] },
    { "name": "Trans Fat", "level": 1, "values": [ { "amount": "0g" }, { "amount": "0g" } ] }
  ]
  ```
- **In the aggregate display**, one panel for two or more foods in a package (101.9(d)(13)),
  each of the `columns` is a food: its `heading` is the food's name, printed beside
  "Nutrition Facts", with its `calories` and, on each line, its `values`, as in the dual
  columns. Unlike them the panel has its `amountPerServing`, printed over "Calories" as in
  the standard display. A column may have the food's own **`servings`** ("about 8") and
  **`servingSize`**, the amount alone (`{ "amount": "(30g)" }`), printed in its column on
  the panel's lines for them, beside the panel's own (`"servings": "Servings per
  container"`, a `servingSize` of "Serving size" and "1/4 cup"). The panel's serving size
  may have no `amount` where every column has one. A column's serving size has no `label`,
  and servings or a serving size in another display's columns are refused.

  ```json
  "servings": "Servings per container",
  "servingSize": { "label": "Serving size", "amount": "1/4 cup" },
  "amountPerServing": "Amount per serving",
  "calories": { "label": "Calories" },
  "columns": [
    { "heading": "Roasted Almonds", "servings": "about 8", "servingSize": { "amount": "(30g)" }, "calories": { "amount": "170" } },
    { "heading": "Trail Mix", "servings": "about 4", "servingSize": { "amount": "(35g)" }, "calories": { "amount": "150" } }
  ],
  ```
- **`servings`** may be left out on a single-serving container, **`footnote`** where
  101.9(d)(9) allows, or set to "*% DV = % Daily Value" where (f)(5) asks for it. A panel
  for infants through 12 months has none, as (j)(5)(ii)(A) says, and one that has one is
  refused.
  **`notSignificantSource`** ("Not a significant source of added sugars"), where 101.9(c)(6)
  or (f)(4) calls for it, and **`caloriesPerGram`** ("Calories per gram: Fat 9, Carbohydrate
  4, Protein 4") are optional. Every other part is required.
- **`caloriesPerGramLines`** sets the calories per gram in columns, as 101.9(d)(10) also
  allows: a line each, `[{ "label": "Fat", "amount": "9" }, ...]`, under
  `caloriesPerGram`, which is then their heading, "Calories per gram:". Lines without it
  are refused, and so are lines in the linear display, which has no columns.
- **`nutrients`** and **`vitaminsAndMinerals`** are lines in the order they print: a `name`,
  an `amount` printed after it, and a `dailyValue` in the column on the right, each left
  out where the line has none. A nutrient's **`level`** is 0 for one that is not indented,
  whose name prints bold, 1 for one under it such as Saturated Fat, and 2 for Added Sugars,
  under Total Sugars. Added Sugars carries its amount in its name, as it prints.
- Each part is one line of text. The footnote, the statement and the calories per gram
  wrap by themselves, and so, in the vertical display, does a nutrient's line too wide for
  the panel ([Designs](designs.md#a-nutrition-facts-panel)). A part that is missing, has
  more than one line, or has a character that could not be read refuses the label and says
  which. Which nutrients appear is not checked: that is the panel's maker's.

In a CSV facts table the JSON is one quoted cell, its quotes doubled, as CSV writes any
quote. The facts' offline copy keeps it as it keeps any column.

## Offline

The station keeps a copy of every read of its item list and of its facts.
When either cannot be read, for example because a share, a service or the register's
computer is down, it prints from the copy and shows the copy's age on its status line.
It does the same when what it reads is not whole: empty, cut short inside a quoted
field, a record with the wrong number of fields, a doubled column, or a column the
station reads missing, as when a file is caught half-written or an export renames its
price column. That read does not replace a whole copy, and the data's problems say what
is wrong with it. Nor does a file from Larder made before the one the station has: what was
stopped since would print again. A copy is used only for the list or table it was read from.

The age counts from the last time the source was read, whether the station prints from the copy
or from what it read. A file from Larder is the exception: its age counts from when Larder made
it, since reading the same file again makes it no newer (D86). A running station reads both
again every few minutes, and loads
again when either changed, went away or came back, so it prints a price change without
a restart, and a station left running is held as one restarted would be.

Stations sets the times under **How old the list and the facts may be**, in its List section,
one set for both: the minutes between reads, from 1 to 1,440, the hours before the counter
warns, and the days before every label is held. *Never* does without either of the last two.
The warning is a line at the foot of the station screen that says which is old and how old, and
stays until it is not. In the station's file they are `checkMinutes` (10), `warnAfterHours`
(24) and `refuseAfterDays` (7) of `offline` in its `products`, and `null` is never. Where the
copies are kept is `folder`, beside the machine's settings by default, which no screen sets.
The details, and what is not done
yet, are in [`data-model.md`](data-model.md#sources-and-snapshots).
