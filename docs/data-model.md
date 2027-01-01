# Data model

**Status: proposed, 2026-11-09.** Of this, only the two source interfaces and the
station's offline copy of its facts are built (*Sources and snapshots*);
the [README](../README.md) and the guides beside this file describe what is built.
Settled decisions are in [`decisions.md`](decisions.md).

**Who holds what.** Products, their versions and figures, and the map from a site's
item numbers to products belong to the facts source. That is Larder for a site that
runs it (D3), or a facts table for a site that does not. Item numbers, names and
prices belong to the item source, usually the register. Gumption holds its designs,
stocks, printers and print records, and reads the rest through the two adapters. The
entities below are what Gumption needs from those sources, whichever program holds
them.

**The FDA rules are split the same way (D3).** Larder decides what a Nutrition Facts
panel *says*; Gumption decides how a label *prints*. See *Rule packs*. Which program checks
what follows from it, and is D48's.

Legal references are marked: **[read]** means checked against the regulation's text in
the eCFR (Title 21 current to 2026-11-05) while writing this; **[not re-read]** means
recorded from memory or a secondary source and to be checked before code relies on it.

## Why change what works

Today a product is a bag of columns from a CSV item list, optionally joined to a facts
table. That is enough to print statements someone else wrote. It is not enough for:

- **A Nutrition Facts panel.** Larder computes what it says; Gumption draws it, in a
  format the package allows, at legal type sizes. Since D22 a column can carry the
  finished panel as JSON, and Gumption draws every display GS1 has a code for from it;
  what Larder computes it from is the rest of this design.
- **Rules that change.** When FDA changes a rounding rule or a daily value, Larder
  computes again from stored inputs; when a type-size or net-quantity rule changes,
  Gumption draws again. Stored outputs cannot be re-rounded.
- **More than one source**, e.g. prices from a register's database and statements
  from a spreadsheet, without a hand-built join per site.
- **Knowing what changed** since the last import, and **what exactly was printed** on
  a given day.

It also mixes two things that differ: the food (its recipe and statements) and the
thing sold (its price, weight and package at one store). A product sold in two sizes,
or at two stores at two prices, is one food and several items.

## Principles

1. **Model the food, the thing sold and the package separately.**
2. **Store inputs, not outputs.** Facts are kept unrounded, with their basis, by
   Larder, which rounds when it computes a panel. Gumption composes only what it owns,
   such as the net-quantity statement, when the label is drawn.
3. **Every value says where it came from**: source, column, row, import.
4. **Law is versioned data (rule packs); the labeler's choices are settings.** Neither
   is code, and no setting can lower a legal minimum.
5. **Sources are read by adapters into a snapshot.** The station prints from the
   snapshot, never straight from a source.
6. **Borrow names before inventing them**: GS1's Global Data Model attributes and
   FDA's own terms.
7. **An unknown is reported, never assumed.** A package whose panel area nobody has
   measured gets no assumed net-quantity minimum; the preflight says it cannot check.

## Entities

### Product: what the food is

| Field | What | Notes |
|---|---|---|
| `id` | the site's key for the food | **opaque**: never parsed, renamed or reused |
| `version`, `status`, `effective` | one row per version of the food | a new recipe or a corrected spec sheet is a new version under the same `id` |
| `name` | statement of identity | 21 CFR 101.3 |
| `ingredients` | the ingredient statement, as it prints | 101.4. Blank says that nobody has recorded it, and a label that prints ingredients is refused (D66) |
| `noIngredientList` | `yes` for a product that needs no ingredient list | the labeler's to say. Without it, "none needed" and "not known yet" look alike |
| `allergens` | the statement as it prints | see below |
| `allergenList` | which allergens the food has, as data | proposed; see below |
| `warnings` | other statements, as they print | warnings with rules of their own get their own pack; see *Rule packs* |
| `panel` | the finished Nutrition Facts panel | see below |
| `approval` | whether somebody has approved this version, with a note of why not | built for a row of a table, a list or the item values (D80, D81); a server's is not settled, see below |

**Product ids are opaque.** A maker's item number can change while the food does not,
and some sites build ids from names. So code never parses an id, and an id is never
renamed or reused.

**Approval.**
Whoever keeps the facts keeps their approval, and Gumption only reads it. A table says it once
for a row, which is one version of a product. A server may say it of each fact by itself, and
then a label that prints only the ingredients would turn on fewer of them. So the table's
column is not the form for a server. What a station needs from one, whatever the form:
- **the state as it stands for this site,** for each fact a label can print, since sites may
  differ in who has to approve;
- **the reason with it,** so that staff read why, and never find a product missing;
- **not approved where nothing is said.**

A station that reads such a server and maps a column to `approval` as well is set up wrongly,
and is to be told so: whoever mapped the column would believe that it still counts.

Not settled, and Larder's to say: its form; whether it sends the words of a fact that is not
approved, which a station that does not ask would print; which version it serves while a new
one waits; and whether a product as a whole is ever signed off.

**Allergens.**
The statement as printed stays the site's wording. The preflight reads it against the
ingredients' words (D36, D47), and cannot see an allergen no word gives away, nor know what a
supplier has answered. A list of what the food has would let it (D48).

*Proposed 2026-12-27, not built: `gumption.allergens/1`,* JSON in one field, as a panel is, so
a facts table can carry it in a column, `allergenList`, and Larder in its API:

```json
{
  "format": "gumption.allergens/1",
  "contains": [
    { "allergen": "milk" },
    { "allergen": "tree nuts", "detail": "almonds" },
    { "allergen": "fish", "detail": "anchovy" }
  ],
  "mayContain": [ { "allergen": "sesame" } ],
  "cleared": [
    { "allergen": "peanuts", "ingredient": "peanut oil", "because": "highly refined" }
  ]
}
```

- **`allergen`** is one of the nine US major food allergens: milk, eggs, fish, crustacean
  shellfish, tree nuts, wheat, peanuts, soybeans, sesame [read: 21 U.S.C. 321(qq)].
- **`detail`** is the kind of nut or species, which the law asks for with tree nuts, fish
  and crustacean shellfish [read: 21 U.S.C. 343(w)(2)]. An entry for one of those without it
  is refused. Any species may be named, since there are too many to list.
- **`contains` is every major allergen in the food.** Empty says that it has none; no list
  at all says that nobody has said. The two must never look alike, so `contains` is
  required.
- **`mayContain`** is what the advisory wording names. The law defines none [read: FDA's
  allergen guidance, D.12], so it is optional, and left out says nothing.
- **`cleared`** answers a question the ingredients' words raise. `ingredient` is the words as
  the ingredients print them, and `because` is one of three:
  - `highly refined`: an oil, or something made from one [read: 21 U.S.C. 321(qq)(2)(A)];
  - `exempted`: by petition or notice to FDA [read: 321(qq)(2)(B)];
  - `not the allergen`: the words only sound like it.

  It clears those words and no others: when the ingredients change, the question comes back.
- **A list that cannot be read is said and not used**, and the words are read as they are
  without one.

What the preflight would do with it, on the label as it prints:

| The list | The label | Said |
|---|---|---|
| contains it | the "Contains" statement does not name it, or there is none and the ingredients do not | the label leaves out an allergen the food has |
| does not contain it | the "Contains" statement names it | the label names an allergen the list does not |
| neither contains nor clears it | the ingredients' words name it | the ingredients and the list disagree |
| clears it | the ingredients have those words | nothing |
| none | | D36's and D47's findings, as now |

Against GS1's vocabulary, version 1.19 [read 2026-12-27]: `contains` and `mayContain` are its
`CONTAINS`, "Intentionally included in the product", and `MAY_CONTAIN`. Its `FREE_FROM` has no
equal here: an allergen not in `contains` is no ingredient, which promises less. Its allergen codes come in two
sets, such as `AM` and `MILK`, the second read with the regulation it names. The words here
are the ones a label prints; a code beside them is Larder's to keep. Nothing in it was found
that says why an ingredient is not an allergen, which `cleared` does.

Open, for when it is built:
- whether a label that leaves out an allergen the list has is refused rather than put to
  review. D36 does not refuse, for want of a source that knows; this would be one. Meat
  and poultry are still USDA's, and the list does not say which a food is;
- whether `mayContain` is compared with the advisory wording at all.

**The panel.**
- **With Larder,** Gumption receives the panel finished: the figures rounded, the
  serving size and servings per container chosen, what appears and what is left off,
  and the format the package allows. Gumption draws it, and refuses a panel it cannot
  draw or whose content is incomplete. It does not compute it again.
- **Without Larder,** a site supplies the panel's figures as they should print, as a
  previous label program would have taken them.
- **The panel's inputs are Larder's design:** figures with their basis and precision,
  the serving category, the product's form, and claims.
- **The description of a finished panel is the one contract** between the programs
  (D3). Gumption's proposal, as built, is `gumption.nutrition-panel/1`
  ([Product data](product-data.md#nutrition-facts)): every part as text in the order it
  prints, a nutrient's indent, and the display by GS1's code. Larder, at its start, may
  change it; the `format` says which version a panel is in. Version 1 grew six times
  before any release read it (the last, 0.4.2, came before it): the calories' `basis` and
  the "Not a significant source" statement, which the tabular and simplified displays
  print; the linear display, in which there is no Daily Value heading and each daily value
  says "DV"; the dual columns, a panel's `columns` and each line's `values`; a column's
  own calories `basis`, which the tabular dual columns print under its figure; a
  column's own `servings` and `servingSize`, each food's in the aggregate display; and
  `caloriesPerGramLines`, the calories per gram in columns.
  From the first release that reads it, a change is a new version.
- **Larder lines a dual-column panel's columns up.** A data pool sends each column as a
  whole set of nutrients, keyed by a code (GS1's `nutrientHeader`, one for each
  preparation state or basis), and leaves the receiver to join them. Gumption takes them
  joined, as they print: one line for each nutrient, with one value for each column, in
  the columns' order. Larder holds the codes the join needs, and decides which sets are
  columns and in what order; Gumption has only the printed names, and would have to match
  them.
- **Not in it yet: what each figure means.** GS1's data pool sends each nutrient as a code,
  a number, a unit and a precision (exact, approximately, less than), and ESHA's Genesis
  sends the printed text beside the rounded and the raw number. Gumption draws text and
  would use none of them, so they are left for Larder to add when something uses them,
  such as a check that a figure and its text agree. A member Gumption does not know is
  refused, so adding one is a new version.

### Item: what is sold, where

| Field | What |
|---|---|
| `site` | the store or station group selling it |
| `code`, `codeType` | the item number: a register's PLU or item code, or a GTIN |
| `product`, `effective` | the product's `id`, and from when; an item can be re-pointed at another product, so the mapping is dated |
| `version` | optional: pin the product version that prints, overriding the date (see *Which version prints*) |
| `name` | the name as sold, where it differs from the product's, e.g. a register's short name |
| `price`, `pricePer` | what the price is for: `lb` or `each` (built, D30) |
| `netQuantity` | see *Net quantity* |
| `package` | the package's `id` |
| `design` | the label design for this item |
| `printedHere` | `false` for goods labelled by their maker: on the shelf, in the data, but never printed by a station |

### Package: what it goes in

Keyed by **container type** (a bag size, a tub, a box), with items pointing at it.
One label stock may go on many package types.

| Field | What | Why |
|---|---|---|
| `id`, `stock` | the package and the label stock used on it | |
| `principalDisplayPanelArea` | square inches, or **unknown** | sets the net quantity's minimum height, 21 CFR 101.7(i) [read]; unknown means the preflight reports it cannot check, rather than assuming 1/16" |
| `labelableArea` | square inches of the whole package available for labeling, or unknown | sets which Nutrition Facts formats and small-package rules apply [not re-read] |
| `netQuantityPlacement` | `bottom 30%`, `elsewhere` or unknown | 101.7(f) requires the net quantity within the bottom 30% of the principal display panel, in lines parallel to its base, unless the panel is 5 sq in or less [read]. That is where the label goes on the package, which the label alone cannot show, so it is recorded per package |

Since 2026-12-31 the rule pack works out the net quantity's minimum height from the area
(D79). A design gives the front of the package its label goes on, and a product its own in
`packageFront`, by its lengths or its area. One that nobody has given is listed by the
preflight rather than held to 1/16" in silence. Until packages are a table of their own, a
facts source gives `principalDisplayPanelArea` through that field, written `54 sq in`.

### Site

| Field | What |
|---|---|
| `id`, `name` | |
| `packedBy` | name and place of business, 21 CFR 101.5 [not re-read] |
| `rulePacks` | which rule packs apply, e.g. `us-fda` and `us-ca-prop65` |
| policy settings | see below |

### Print record

A print record holds:
- when, which station, item, quantity, and the pack date or lot code;
- **which snapshot, product version, rule-pack versions, design version and Gumption
  version** produced the label, and on which printer;
- how the version was chosen (see *Which version prints*);
- a hash of the bitmap sent to the printer.

That answers "what exactly did we print that day" for a recall. It also lets a
correction find the labels already on the shelf. For foods on FDA's Food Traceability
List, FSMA 204 asks for traceability lot codes; FDA will not enforce it before
July 20, 2028 [not re-read].

The station keeps its records and sends them to a facts source that takes them, such
as Larder. Each record carries the station's own sequence number, so it can be sent
again after a dropped link without being counted twice.

**Asking a station for labels** goes the other way: a program leaves a file of items and
quantities in the station's folder (D42). Larder needs nothing of its own to use it, and if
it sends orders over its API instead, they would wait on the same screen and print no more
by themselves than a file does.

## Which version prints

When a recipe changes, stock made to the old recipe sells first, so "the current
version" and "the version on the shelf" differ for a while. A site that packs from
bulk has the same gap at the packing table: old bulk stock can still be bagged after
the new recipe takes effect. If the label follows the calendar, it misdeclares that
stock.

- **A correction** (the old version's statement or figures were wrong) moves every
  station to the new version at once.
- **A new recipe** applies to the stock made to it. While stock of both versions may
  be on hand (an **overlap**), the station asks which stock is being packed, and shows
  what differs, e.g. a colour additive present in one and not the other.
- **How to tell the stocks apart** is recorded on each version where the maker says: a
  new item number on the case, a lot, or a best-by date. The overlap prompt shows it.
- **Where no mark is known,** the site cuts over by hand, per station.
- Outside an overlap, the version in effect on the pack date prints. An item may pin a
  version to override that.
- The print record names the version and how it was chosen: by date, at the prompt,
  pinned, or by a hand cutover.

## Net quantity

The net-quantity statement is **composed by the rule pack**, not written as a format
string in each design, because a per-design `weightFormats` string cannot express 21
CFR 101.7(j)(1).

*Built, 2026-11-09, for fixed weights, and 2026-12-17 for counts (D19).* **The form is
the design's and the law is Gumption's (D4).** A design names its form in its token, e.g.
`{netQuantity:upper lb-oz grams}`, and Gumption composes the statement from the
product's `fixedWeight` and `count` and holds it to 101.7 for the package in hand.
Nothing has a default: a token that does not say what a package needs is refused, naming
the options. A `weightFormats` line that prints ounces only is refused for a package of
1 lb or more. A product with no weight or count, or a design that prints no statement
for a product with one, is reported, citing 101.7(a). Packages weighed as they are packed
are stated from the weight staff type, since 2026-12-25 (D30).

- **Weight, under 4 lb:** in ounces. From 1 lb, the pounds follow in parentheses
  (101.7(j)(1)) [read]. The remainder may be ounces, a common fraction or a decimal;
  101.7(m)(1)'s examples are "Net Wt. 24 oz (1 lb 8 oz)", "(1 1/2 lb)" and
  "(1.5 lb)". The law allows all three, so which one is the **design's**, named in its token.
- **Weight, 4 lb and over:** in pounds, with the remainder as above (101.7(k)) [read].
- **Fractions and decimals:** a common fraction in halves, quarters, eighths, sixteenths
  or thirty-seconds, in lowest terms; a decimal fraction to two places at most (101.7(d))
  [read, 2026-12-18]. Gumption never rounds a weight it was given, so a weight in more
  places is refused, and so is a pounds form that would need them (17 oz is 1.0625 lb),
  naming the forms that would not. The exception for a commodity whose trade custom uses
  other fractions is not taken: `lb-oz` states every weight in two places.
- **The words:** "net weight" must be used for a weight; abbreviations such as
  "Net wt." are fine (101.7(j)(3)) [read].
- **Random packages** (one of a lot of varying weights with no fixed pattern): over
  1 lb, pounds and decimals to at most two places; at 1 lb or under, decimal pounds
  may replace ounces, e.g. "Net Wt. .75 lb" (101.7(j)(2), (m)(5)) [read].
- **Metric:** FDA's rule says a metric statement "may also appear" (101.7(p)) [read],
  but the packaging law it implements requires one, "except ... foods that are packaged
  at the retail store level" (15 U.S.C. 1453(a)(2), (a)(6), since 1992) [read]. NIST
  Handbook 130's packaging regulation, as states adopt it, requires both systems and
  makes the same exception (§6.1, §11.32(a), 2027 edition) [read]. So whether to print
  grams is the **design's**, for the packages it is used on; grams are rounded down, so
  they never overstate the contents. A station setting saying that its packages are
  packed at the retail store, so that a design without grams is refused elsewhere, is
  not built.
- **Kinds of `netQuantity`:**
  - `fixed weight` (value and unit);
  - `random weight` (each package weighed);
  - `count`, alone or with a weight (D19). 101.7(a) allows "numerical count, or a
    combination of numerical count and weight or measure", and 101.7(o) gives "net
    weight plus numerical count" as its example [read]. A count alone must give
    adequate information, or be combined with a weight (101.7(c)) [read], so it prints
    only for a product the labeler has marked `countAlone`.
- **Open:** goods priced by count whose weight varies by piece.
  - **The form 101.7 plainly allows** is the actual weight of each package as a
    random package, with the count, e.g. "2 PIECES, NET WT 0.53 LB" (101.7(j)(2) and
    (o)) [read]. The package is weighed when it is labelled, and staff type its weight:
    built, 2026-12-25 (D30).
  - **A stated minimum weight is not acceptable.** 101.7 bars qualifying terms that
    exaggerate (101.7(f)) and requires an accurate statement (101.7(q)); the packaging
    law bars "any qualifying words or phrases" with the statement (15 U.S.C. 1453(b));
    and NIST Handbook 130's packaging regulation bars "minimum", "not less than" and
    "approximately" by name (§6.14, 2027 edition) [read].
  - **So** such an item must carry its actual weight or be refused.

## Claims

Claims are Larder's (D3). They come from a fixed list of terms, each with the
conditions under which it may be made (101.60 and 101.61), and they change what the
panel may omit and whether its exemptions apply (101.9(j)) [not re-read]. A fixed list
means a term FDA does not define cannot reach a label as free text. Gumption prints a claim as its facts source gives it.

## Sources and snapshots

**Two kinds of adapter, built 2026-11-09.** The loader depends on two interfaces and
on neither kind of source's insides:
- **`IItemSource`:** a site's items, as a header and one row per item. It answers
  "what is item 101?";
- **`IFactsSource`:** the facts for an item. It answers "what are its facts?". A facts
  source either keeps its own map from item codes to products, as Larder does, or names
  an item-list column that carries the product id.

Today's CSV item list, and its `facts` join (table, keys file, `include`, `expect`), are
the first adapters, and configurations are unchanged. Two real
item lists gave byte-identical preflight reports before and after the split.

**Item sources, against where small food retailers keep their lists.** *Researched
2026-12-15; the quotations were checked on the vendors' own pages, and the rest is as the
research read it.* No survey found counts which registers small US food retailers use,
and one grocers' association page names about 30 register vendors serving grocers, none
shown to hold most of them. So Gumption reads through generic adapters, each reading the
whole list, rather than a connector for each grocery register:
- **A file**, its columns matched by header: built, for CSV, and since 2026-12-15 for
  text separated by tabs, semicolons or pipes, as the station's `delimiter` names. Every kind of shop can
  make one: a spreadsheet, the manual item export of each cloud register whose export
  was documented, and scale-management software's export. No register was found that
  exports on a schedule, so a file is as current as the last export; the station shows
  how old its copy is. An Excel workbook is read as it is, since 2026-12-25 (D32). A watched
  folder is next.
  - The separator is the site's to set, as the encoding is, never guessed from the
    file. A guess from the first lines, as a sniffer makes, takes a header that holds
    more semicolons than commas for a semicolon list without a word, and reads the
    list differently when a register's export changes. Set, a file read with the wrong
    one reads as one column, a fault that names the separator it looks to have, or as
    columns the station does not read, also a fault; either way the station prints
    from its copy.
  - Fixed-width text, which BarTender also reads, is not built: each column's place
    would be set by hand, and no site has needed it yet.
- **A read-only ODBC query**, for a register's own database: built 2026-12-15, through
  `System.Data.Odbc` (part of .NET, MIT) and whichever ODBC driver the site installs.
  The on-premises back offices researched mostly keep their items in Microsoft SQL
  Server on a store computer. None was found to publish its schema or to permit other
  programs to read it, so the query is site configuration, and the program carries no
  particular register's tables. Until a second site runs the same register, there is no
  preset for it.
  - A station's `products` names `"kind": "odbc"` and an `odbc` section: the
    `connection` string, one `query`, and `timeoutSeconds` (default 15, the time ODBC
    gives a connection). The query's columns are the list's, mapped by `columns`,
    filtered and worked out by its rules (D17) as a file's are, and the station keeps a
    copy of what it read.
  - The query must be one statement that reads: it begins with `SELECT` or `WITH`,
    holds no second statement, and names no word that writes (`INSERT`, `UPDATE`,
    `DELETE`, `MERGE`, `INTO`, `DROP`, `EXEC` and the like) outside its quotes and
    comments. Looking for a `;` is not enough, since SQL Server runs
    `SELECT * FROM Items DROP TABLE Items` as two statements. That check is the second
    layer; the first is a database login that can only read.
  - The connection string is in the station's file, with the rest of its setup, and may
    not hold a password: the site's configuration is plain text, and a shared site
    copies it to every station. A station connects with Windows sign-in, or through a
    data source set up on it.
  - A database that cannot be reached, or a query it refuses, is a list that cannot be
    read, in the driver's words: the station prints from its copy. A result with no
    rows, a column with no name or a name twice is not a whole list. Values are written
    as the database holds them, the same on every computer: a `money` price of 8.49 is
    `8.4900`, text loses the padding of a fixed-width column, and a date is
    `yyyy-MM-dd`.
  - The configuration's checks warn of a driver or data source the checking computer
    lacks, as a program of its own kind (64-bit or 32-bit) sees them, and never query
    the database. Nor do the setup's: a column the query lacks is reported when the
    station loads.
  - *Ruled out:* **the whole connection string as the station computer's own
    setting**, as first planned. The server, database and driver are not secret, and
    belong with the rest of the station's setup, which the Design screen and a shared
    site carry; only a password is. **Reading inside a transaction always rolled
    back**, to undo a write that got past the check: drivers for files and some
    engines refuse transactions, and the read-only login does that job.
  - *Built, 2026-12-15:* **the Design screen's Station tab, now Stations (D14), sets a database list up.**
    *Products come from* chooses a file or a database, each keeping its settings while
    the other is chosen. The connection and query are checked as they are typed, and
    read on **Test**, away from the screen. An edit never reads a database, unless it
    was read with those settings before, since one that does not answer would hold the
    screen until its timeout. The screen still reads a station's database once, on the
    screen, when it first shows the station, as it reads a file; that wait is the one
    left. The preview and the column choices show what was read, and a list is read once
    until Reload or Test, rather than once for each. The timeout stays in the station's
    file.
  - *Built, 2026-12-15:* **a database user's password, kept by each station computer.**
    The connection names the user (`UID=reader`); the password is entered in the product
    list panel, beside the connection, in the guided setup or on Stations (it was
    Settings' until the panel took the list whole, D15), and kept in the computer's
    `settings.json` encrypted for the machine, for
    the reasons D8 gives for a shared site's. It reaches the source in memory only,
    added to the connection as `PWD` in braces with each `}` doubled, so a `;` in it
    stays the password's. A password that cannot be decrypted is a database that cannot
    be read, so the station prints from its copy, and says the password is why (D61). A
    station whose list cannot be read, with no copy, is a load error, as D15 has it, and
    its guided setup, from the menu, says why on its products step and takes the
    password or another list there.
    - *Ruled out:* the password in the station's file, encrypted. The file is shared by
      every station, and Windows encrypts for one computer, so a shared site would need
      a key of its own to hand out, which is a password again. The whole connection
      string kept by the computer: the server, database and user are not secret, and
      belong with the rest of the station's setup.
  - The preflight tool reads such a list on the computer that keeps its password:
    `--settings` names that computer's settings file, and checks the station it runs as
    the way it prints there. On any other computer Windows will not decrypt the password,
    so the list cannot be read.
- **Square's catalog**, read with a token the merchant makes in their own account.
  Square's documentation: "For custom integrations that only access your own Square
  account, personal access tokens are suitable for production use." It also documents
  reading only what changed since a given time. Toast, Shopify and Clover after it.
- *Ruled out:*
  - **Microsoft.Data.SqlClient**, Microsoft's own SQL Server library. On Windows it
    loads a native networking library, `Microsoft.Data.SqlClient.SNI.runtime`, whose
    Microsoft licence does not allow distributing it so that it becomes subject to a
    copyleft licence, as shipping it with an AGPL program would.
  - **A connector for each grocery register**, or queries shipped with Gumption:
    nothing says which registers would cover most stores, and with no published schema,
    a shipped query would be a guess. Revisit with a real site's schema, seen and
    tested.
  - **Anything that needs an address on the internet:** a register's webhooks, which
    Clover's documentation puts plainly ("Localhost does not work for webhooks."), and
    OAuth sign-in, which returns to a web address. A station has none.
  - **A general reader of JSON over HTTP, with a field mapping:** sign-in, change
    cursors, deleted items and how money is written differ by vendor, so each mapping
    would become code. Revisit if several sites use small services that take a plain
    token.

For comparison, BarTender reads text, Excel and ODBC (and from 2021 JSON, Google
Sheets and QuickBooks Online); NiceLabel reads text, Excel, Access, SQL Server and
MySQL, and anything else over OLE DB or ODBC. The research found the same floor at
TEKLYNX and in ZebraDesigner's paid edition: files, and ODBC for any database.

**Facts sources:** a facts table in CSV (built) or on a sheet of an
Excel workbook (built, D39), and Larder (D3), reached through its
published API.

**Typical sources:** a register's own database (read-only) for item numbers, names,
prices, departments and alternate barcodes; a facts table or Larder for statements and
nutrition; at most a one-time seed from a previous label program. A web shop is
usually a consumer of this data, not a source.

**What a station sends up**, to a facts source that takes it, so that nothing outside
the store ever connects to the register:
- **its items:** item number, name, size, barcode, whether active, and, for an item
  packed from bulk, the bulk item it is packed from. Deliveries are of the bulk item,
  so the link is what places a packed item's version;
- **deliveries:** item, date received, quantity, vendor, and the order's reference, so
  that internal moves between stores or stock rooms can be left out;
- **on-hand counts**, for working out which version is on the shelf when stock sells
  oldest first;
- **its print records.**

It never sends prices, costs or anything about customers. Delivery records often carry
a cost per unit, and the adapter leaves that out.

**The snapshot is the station's offline copy.**

*Built, 2026-11-09, for the facts:*
- **Every facts source reads its whole content for the site into a copy** of
  Gumption's own (`FactsCopy`, format `gumption.facts-copy/1`), and lookups run on the
  copy, never on the source. Format 1 holds what today's sources carry: each product's
  columns as they print, the map from this station's item codes to products, and what
  the preflight should report about each.
- **The station app keeps every read:** one immutable file per content, named by its
  SHA-256, and `current.json` saying which is current, when that content was first
  read and when it was last confirmed. From 2026-12-15, only the current file and the
  one before it are kept. It lives beside the machine's settings, in
  `facts\<station>`, unless `products.offline.folder` says otherwise. The preflight
  tool and the Design screen read the source itself and keep nothing; opened from the
  counter, the Design screen uses the station's products as it loaded them.
- **When the source cannot be read, the station prints from the copy** and says so on
  its status line, with the copy's age. The copy is checked against its hash before it
  is used. If there is no usable copy, the station shows the error and prints nothing.
- **The age is measured from the last confirmation, not from when the content first
  appeared.** Facts that have not changed are old but current. The thresholds are
  site settings, `products.offline.warnAfterHours` (default 24) and `refuseAfterDays`
  (default 7). The defaults are a guess; NiceLabel's cloud allows 5 days offline.
  Past the refusal, every label is held: the preflight shows the products as unable to
  print, and Print is disabled. A site may turn the refusal off.
- **Facts read from the source age too, and a running station reads it again.** Every
  `products.offline.checkMinutes` (default 10, from 1 to 1440, as for a shared site),
  between prints, the station reads the source. The same content confirms the facts
  current. Changed content, a source that went away, or one that came back, and the
  station loads again. Past the refusal it loads again to hold every label, as a start
  would. Without the check, facts read at a start would never age, and a station left
  running would print them past the limit. A check that can neither read the source nor
  use the copy leaves the station printing what it read, which ages until the limit
  holds it.
- **A facts table that cannot be read is a warning when the configuration loads,** not
  an error, since the copy covers it.

*Built, 2026-12-14:* **a read that is not a whole table does not replace a copy that
is.** Before, any read that succeeded became current, so a table caught half-written
reached the counter within `checkMinutes`, listed among the data's problems.
- **Not whole** means the file could not be read as the table the station is set up
  for: it is empty, it ends inside a quoted field, a record has a different number of
  fields from the header, a column appears twice, the key column or the status column
  or a column the include filter names is missing (the keys file's `site`, `code` and
  `product` too), or its bytes are not text in its encoding. A file written in place,
  rather than written beside and moved over, is empty or cut short while it is written,
  and a reader that opens it then sees that.
- **The station prints from the whole copy and says why:** the source was read but not
  taken, then each fault. The copy ages, since the source no longer confirms it, until
  the table is whole again or `refuseAfterDays` holds every label. A running station
  loads again when the reason changes: from not readable to not whole, or back.
- **With no whole copy, the newest read is taken,** faults and all, as before: with
  nothing better to print from, the station prints what it has, and says what is wrong.
  The copy records its faults (`faults`, an empty list when it is whole), so a later
  read knows whether there is a whole copy to keep. A copy kept before this has no
  `faults`, is not known to be whole, and holds nothing back; the first read after it
  is checked.
- **Where peers stand.** Programs that reload what they read from files while running
  keep the last good version when a new one is malformed. Prometheus's configuration
  documentation: "If the new configuration is not well-formed, the changes will not be
  applied", and of the files it watches for targets, "Only changes resulting in
  well-formed target groups are applied." Envoy's xDS protocol documentation, of
  configuration read from files: "The last valid configuration for an xDS API will
  continue to apply if an configuration update rejection occurs." Data pipelines call
  the same idea write-audit-publish: a load is checked where no reader sees it, and
  published only if it passes.
- *Ruled out:*
  - **Holding back a read for a product's problems** (several current rows, an
    expected value that does not match, a code mapped twice): each is reported against
    its product, and keeping the whole table back would keep every other product's
    correction from the counter with it.
  - **A count check**, such as holding back a read with far fewer products than the
    copy: what drop is suspicious is a guess for each site. Truncation at a record's
    end is the case it would catch that the faults do not.
  - **Refusing the first read when it is not whole:** with no copy, refusing it would
    leave the station printing nothing at all.
  - **Keeping the reads not taken:** the source still holds the table, and the faults
    say what was wrong with it.

*Built, 2026-12-15:* **the items have a copy too.** Before, the item list was read at
each load and never copied: a list that could not be read stopped the station, and a
running station never read it again, so a price changed at the source reached the
counter only when someone pressed Reload. Reading a register's database (above) would
have tied every label to a back-office computer being on.
- **The station keeps the whole list it read** (`ItemList`, format
  `gumption.items-copy/1`): its header, every row, and what was wrong with it, before
  the filters, the column map and the rules, which apply to the copy as to the list. It
  lives beside the machine's settings in `items\<station>`, or in the `items` folder of
  `products.offline.folder`. It does what the facts' copy does: the station prints from
  it when the list cannot be read or is not whole, its age counts from its last
  confirmation, `refuseAfterDays` holds every label, and a running station reads the
  list again every `checkMinutes`, so it prints a price change without a restart. The
  settings are the facts' (`products.offline`): one policy for both copies, until a site
  needs prices held sooner than facts.
- **Not whole**, for a list, is what it is for a table (empty, cut short inside a
  quoted field, a record of the wrong length, a doubled column, bytes that are not text
  in its encoding), and a list lacking a column the station is set up to read: the item
  number's, a mapped field's (any one of them, for a field mapped to several), or one
  a filter names. Before, a mapped column the list lacked read as a blank on
  every label and said nothing; it is now a line in the preflight report too. A field
  that may come from the facts is left to them. Exports rename columns: Shopify's help,
  of its product export, says a file with "the old singular Barcode column" is "updated
  to Barcodes on the next occasion that you export".
- **A copy is used only for the source it was read from.** A station pointed at another
  list, or another facts table, that cannot be read says so, rather than print the first
  one's content. The facts' copy checks this from now too.
- **Only the copy before the current one is kept**, for both: nothing reads older ones,
  and a list whose prices change every day would fill a station's disk. Before, every
  copy of the facts was kept.
- **Where peers stand.** Scale-management software (Ishida's ScaleLink, Mettler
  Toledo's SmartX, Bizerba's RetailConnect, as the research read their documents)
  imports the host's items into a copy of its own and sends that to the scales, rather
  than have each scale read the host.
- *Ruled out:*
  - **Settings of the items' own** for the copy's age: one policy is simpler to set, and
    no site has asked for two.
  - **Keeping every copy**, as the facts' did: nothing reads them, and the print log
    does not name them.

*Not yet:*
- **Comparing a new copy with the previous one** and listing what changed. Shelf tags do
  not need it: what a tag says is its last print, not the copy before (D29). No register
  was found that hands other programs a batch of its price changes.
- **A facts service is to be addressed by a name the site controls**, never by a
  machine's own name or address, so moving the service to another host changes no
  station.

**Format: JSON files, one per content.** A few thousand products fit comfortably in a
file, and JSON can be read by eye and diffed, with no new dependency and no schema
migrations. *Ruled out for now on the station:* SQLite. It is queryable and
transactional, but the station only reads its copy, and nothing there needs a
database. Revisit if the print log or queries outgrow files. Larder, which is edited,
has its own database (D3).

## Rule packs

A rule pack is the law for one jurisdiction or one law, as versioned data with a
citation on every value. It is shipped with the program, not edited by users, and
tests pin each value to its citation. State law counts as "US" under D1.

**The rules are split by job, and nothing is shared (D3).**
- **Larder's: what the panel says.** Rounding, daily values and the serving size;
  servings per container, or "varied" for packages weighed at packing; which nutrients
  appear and which may be left off; which format the package's size allows; the
  allergen line and the order of ingredients.
- **Gumption's: how a label prints.** Type sizes, the 101.2(c) floor and the 3:1 cap;
  the net quantity's heights, placement and wording; and drawing each panel format.
- **The contracts** are the API's description of a finished panel, and the proposed list of a
  food's allergens (*Product*). The rules are still each program's own: Gumption's words for
  allergens are for reading a label, and decide nothing about a food (D48).

**Gumption's pack is `us-fda`,** shipped with the program as data
(`Gumption.Typography/Rules/us-fda.json`), each value with its citation. Its format
follows three rules, so that a rule never hides in code:
- conditions are named kinds the program knows, never an expression language;
- the labeler's choices (pounds as "1 LB 12 OZ", "1 3/4 LB" or "1.75 LB"; metric on or
  off) are site settings, never baked into the pack;
- how a face is measured is the program's business; the pack says what is measured
  (the "o", or capitals) and to what height.

**`us-fda`, first version, built 2026-11-09.** It holds what the code held as
constants, and the values the net-quantity wording uses. A test pins each value to its
citation:

- **Required statements:** letters at least 1/16 inch (21 CFR 101.2(c)) [read].
  - Measured on the lowercase "o" where lowercase letters are used, otherwise on
    capitals (101.7(h)(2), which 101.2(c) applies) [read].
  - No letter more than three times as high as it is wide (101.7(h)(1)) [read].
  - The 1/32" relief in 101.2(c)(2) is only for individual serving-size packages
    served with meals and not sold at retail [read].
- **Net quantity of contents** (101.7) [read]:
  - minimum height by principal display panel area: 1/16" up to 5 sq in, 1/8" up to
    25, 3/16" up to 100, 1/4" above 100, 1/2" above 400 (101.7(i));
  - 1/16" more if blown, embossed or molded rather than printed;
  - boldface (101.7(h));
  - on the principal display panel (101.7(e));
  - set apart from other text by space tied to the lettering's height and width, and
    placed in the bottom 30% of the panel (101.7(f));
  - its wording as set out under *Net quantity*.
- **Nutrition Facts, done 2026-12-23 for the standard, simplified, tabular and linear
  displays, and 2026-12-24 for the others GS1 has codes for (D22):** each part's minimum
  size in each display, the heading's, the leading and what is bold, from 101.9(d), (e)
  and (j)(13) [read], and Appendix B's rules, which a design names, with the tabular bars
  and the dual columns' lines measured from 101.9's samples; the linear display's
  punctuation from its sample. Rounding, serving sizes, claims, assortments (101.9(h)) and
  recipe-computed figures (101.9(g)(8)) are Larder's.

**`us-state-date-labels`, built 2026-12-24 (D24).** The words California and New York set
beside a food's quality or safety date, what each exempts, and the day each starts, from
the statute and the bill [read]. It is one pack for all states, since a label sold in
several takes words every one of them has. A station names those that apply.

**`us-food-allergens`, built 2026-12-26 (D36).** How a "Contains" statement names the major
food allergens and its type size beside the ingredients', from the statute and FDA's guidance
[read]; since D47, what an ingredient list calls an oil that is an allergen and one that is
not. Which allergens a food has is Larder's, or the facts table's.

**`us-ca-prop65`, built 2026-12-26 (D37).** The words and form California accepts for a
warning on a food's label (27 CCR 25602 and 25607.1 to 25607.2) [read]: its three opening
words, its full, short and acrylamide texts, the box, and the short form's 6 points. A food's
warning carries no symbol. The old short form that names no chemical, allowed on products
made before 2028-01-01, is in 25603(c), for products other than food.

The rule that a short-form warning be no smaller than the largest type of the label's
other consumer information was struck on the same date, so nothing ties a warning's size
to another element's. Some court settlements still require it of the parties to them
[search summaries; one settlement read]. How "6-point type" is measured is not stated;
the font's nominal size is the likely reading [inference]. In the 13 Windows faces
measured on 2026-12-23, a regulated element's 1/16" floor was 7.8 to 9.5 points for
mixed case and 6.2 to 7.1 for capitals: above 6 points in each, though a face whose
capitals stand over three quarters of its em would fall under it.

Split by job: whether a product needs it and its wording are Larder's, or a facts
table's, kept as plain text. The bold signal word, the box, the type size and the
placement are the design's and Gumption's (D21). A field inside a bold run prints bold,
so the signal word can be the design's text or a value from the facts source.

**No pack for bioengineered food (7 CFR 66) or country of origin (7 CFR 65)** [read
2026-12-26] (D38). Both turn on an ingredient's source, which Larder could record from a
supplier's papers; the words are then a statement of the product's like any other.

Every label records the packs and versions it was checked against. A new pack version
re-runs the preflight over every product in the current snapshot and reports what
changed and what is missing.

**"The floor is not a setting" still holds.** The pack is curated, cited data, not
configuration, and a site may raise a minimum but never lower one.

**How other jurisdictions differ**, for when D1 reopens: the EU measures the
**x-height**, at least 1.2 mm, or 0.9 mm where the largest surface is under 80 cm²
(Regulation 1169/2011). Canada measures the lowercase "o", at least 1.6 mm, or 0.8 mm
where the principal display surface is 10 cm² or less (SOR/2018-108). So **what is
measured** is a property of the pack. `FaceMetrics` already reads both the "o" and
the x-height.

## Policy settings

Where the law lets the labeler choose, the choice is configuration with no default:
the design's where it is how the label reads, the site's otherwise. It is recorded with
the pack version, so a label can say which choices it was drawn under:
- how the pounds are written, whether grams are printed, and in which letters: the
  design's, in its `{netQuantity}` token (D4);
- advisory ("may contain") wording;
- the panel's own choices, such as how a trace amount is shown and the basis for
  percent daily value, are Larder's settings.

## Barcodes and item codes

Built, since 2026-12-25: a price in a UPC-A or an EAN-13 (D31), and GS1-128 and GS1
DataMatrix, with the check digit of a GTIN in one (D35).

Not built:
- the check digit of a GTIN as the list is read, before a label needs it;
- GS1 DataBar, which loose produce carries;
- GS1 Digital Link in a QR code: a design can write the address itself, such as
  `https://id.gs1.org/01/{gtin}`, but nothing checks it.

GS1 US's "Sunrise 2027" targets retail scanners being able to read 2D codes by the
end of 2027. GS1 calls it a readiness milestone, not a mandate, and linear barcodes
stay.

## Open questions

1. **Package areas** are often unknown at first: nobody has measured the bags. The
   model reports what it cannot check until they are recorded.
2. **Count-priced goods whose weight varies:** see *Net quantity*.
3. **Random weight:** NIST Handbook 130's packaging regulation (2027 edition), as states
   adopt it, requires the net weight, the unit price and the total price on such a package
   offered at retail (IV-A6.16) [read]. With all three it is exempt from that regulation's
   metric, type size, location and free area rules (IV-A11.1), and from 101.7's type size,
   dual declaration and placement rules (21 CFR 1.24(a)(2)) [read]. Gumption takes neither
   type size exemption: its floor is not a setting. Open: the price per pound of a package
   priced each whose weight varies.
4. **Nutrients:** the vocabulary, and its mapping to GS1's nutrient type codes. Not yet
   checked.
5. **Field names** beyond allergens, against GS1's Global Data Model. Not yet checked.

Settled: product ids are opaque, packages are keyed by container type,
and claims are a fixed list.

## Migration

Existing configurations keep working:
- the item list's `columns` and the `facts` join become CSV adapter configuration;
- `minLetterHeight` and `minLetterHeightField` stay as raise-only overrides, which a net
  quantity's are since the package's front sets its minimum (D79);
- designs are unchanged, except that the net-quantity line moves from each design's
  `weightFormats` to the rule pack.

Code changes, in this order:
1. **done, 2026-11-09:** the item source and facts source interfaces, with the CSV
   adapters behind them;
2. **done, 2026-11-09, for the facts:** the station's offline copy, written by every
   facts source; on 2026-12-14, a read that is not a whole table does not replace a
   whole copy; and on 2026-12-15, the items have a copy too;
3. **done, 2026-11-09, for fixed weights:** Gumption's `us-fda` pack as data, holding
   today's printing rules, and `{netQuantity}` composing the statement from it;
4. the Larder facts source, which is Gumption's, against Larder's published API;
5. packages, product versions and claims, as the facts sources provide them.
