# Data model

**Status: proposed, 2026-11-09, and reviewed the same day by the first site.** The
review's outcomes are folded in below. Nothing here is built yet;
[`README.md`](../README.md) describes what is built. Settled decisions are in
[`decisions.md`](decisions.md).

Legal references are marked: **[read]** means checked against the regulation's text in
the eCFR (Title 21 current to 2026-11-05) while writing this; **[not re-read]** means
recorded from memory or a secondary source and to be checked before code relies on it.

## Why change what works

Today a product is a bag of columns from a CSV item list, optionally joined to a facts
table. That is enough to print statements someone else wrote. It is not enough for:

- **A Nutrition Facts panel computed from facts.** That needs figures before
  rounding, the basis they were measured on, and the inputs for serving size, none of
  which the bag of columns carries.
- **Rules that change.** When FDA changes a rounding rule or a daily value, labels
  must be re-rendered from stored inputs. Stored outputs cannot be re-rounded.
- **More than one source**, e.g. prices from a register's database and statements
  from a spreadsheet, without a hand-built join per site.
- **Knowing what changed** since the last import, and **what exactly was printed** on
  a given day.

It also mixes two things that differ: the food (its recipe and statements) and the
thing sold (its price, weight and package at one store). A product sold in two sizes,
or at two stores at two prices, is one food and several items.

## Principles

1. **Model the food, the thing sold and the package separately.**
2. **Store inputs, not outputs.** Facts are kept unrounded, with their basis; rounding
   and format are applied when the label is drawn.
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
| `ingredients` | the ingredient statement, as it prints | 101.4 |
| `allergens` | a list of `{ allergen, containment, detail }` and the statement as it prints | see below |
| `warnings` | other statements, as they print | warnings with rules of their own get their own pack; see *Rule packs* |
| `nutrition` | `{ basis, servingGrams?, precision, source, values }` | see below |
| `raccCategory` | the product category from 101.12(b), Table 2, and how it was chosen | a choice the table leaves open is marked provisional [not re-read] |
| `form` | `discrete { unitGrams }` or `bulk { measure, gramsPerMeasure }` | serving size and household measure [not re-read] |
| `claims` | see *Claims* | |

**Product ids are opaque.** A maker's item number can change while the food does not,
and some sites build ids from names. So code never parses an id, and an id is never
renamed or reused.

**Allergens.**
- `allergen` is one of the US major food allergens: milk, eggs, fish, crustacean
  shellfish, tree nuts, wheat, peanuts, soybeans, sesame (FALCPA, with sesame added by
  the FASTER Act from 2023) [not re-read].
- `detail` holds the species, which the law asks for with tree nuts, fish and
  crustacean shellfish [not re-read].
- `containment` is `contains` or `may contain`. The second is voluntary, advisory
  wording, not a declaration the law defines [not re-read].
- GS1 equivalents are `allergenTypeCode` (BMS 375) and `levelOfContainmentCode`
  (BMS 376).
- The statement as printed stays the site's wording. The structured list lets the
  preflight check that the statement names every allergen it should.

**Nutrition.**
- `basis` is `per 100 g` or `per serving` (with `servingGrams`).
- `precision` is `measured` (lab or calculated, unrounded) or `declared` (copied from a
  printed panel, already rounded). A declared figure cannot be faithfully re-rounded
  or rescaled to another serving, and the panel generator must know which it holds.
- `values` maps a nutrient to an amount and unit. The nutrient vocabulary is an open
  question.

### Item: what is sold, where

| Field | What |
|---|---|
| `site` | the store or station group selling it |
| `code`, `codeType` | the item number: a register's PLU or item code, or a GTIN |
| `product`, `effective` | the product's `id`, and from when; an item can be re-pointed at another product, so the mapping is dated |
| `version` | optional: pin the product version that prints, overriding the date (see *Which version prints*) |
| `name` | the name as sold, where it differs from the product's, e.g. a register's short name |
| `price`, `pricing` | `each`, `by weight` (price per unit of weight) or `by count` |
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

Today the net quantity's minimum height is a per-product field someone has to work
out (`minLetterHeightField`). With the panel area on the package, the rule pack works
it out.

### Site

| Field | What |
|---|---|
| `id`, `name` | |
| `packedBy` | name and place of business, 21 CFR 101.5 [not re-read] |
| `rulePacks` | which rule packs apply, e.g. `us-fda` and `us-ca-prop65` |
| policy settings | see below |

### Print record

When, which station, item, quantity, pack date or lot code, and **which snapshot,
product version, rule-pack versions and design version** produced the label, and on
which printer. That answers "what exactly did we print that day" for a recall. For
foods on FDA's Food Traceability List, FSMA 204 asks for traceability lot codes; FDA
will not enforce it before July 20, 2028 [not re-read].

## Which version prints

When a recipe changes, stock made to the old recipe sells first, so "the current
version" and "the version on the shelf" differ for a while. By default an item prints
the product version in effect on the pack date. An item may pin a version to override
that. The print record names the version either way.

## Net quantity

The net-quantity statement is **composed by the rule pack**, not written as a format
string in each design. Today's per-design `weightFormats` cannot express 21 CFR
101.7(j)(1).

- **Weight, under 4 lb:** in ounces. From 1 lb, the pounds follow in parentheses
  (101.7(j)(1)) [read]. The remainder may be ounces, a common fraction or a decimal;
  101.7(m)(1)'s examples are "Net Wt. 24 oz (1 lb 8 oz)", "(1 1/2 lb)" and
  "(1.5 lb)". The law allows all three, so which one is a **site setting**.
- **Weight, 4 lb and over:** in pounds, with the remainder as above (101.7(k)) [read].
- **The words:** "net weight" must be used for a weight; abbreviations such as
  "Net wt." are fine (101.7(j)(3)) [read].
- **Random packages** (one of a lot of varying weights with no fixed pattern): over
  1 lb, pounds and decimals to at most two places; at 1 lb or under, decimal pounds
  may replace ounces, e.g. "Net Wt. .75 lb" (101.7(j)(2), (m)(5)) [read].
- **Metric:** a metric statement "may also appear" (101.7(p)) [read]. It is optional
  under FDA, so whether to print grams, and how to round them, is a **site setting**.
  Whether a state's adoption of NIST Handbook 130 requires it on retail-packed goods
  is unverified.
- **Kinds of `netQuantity`:**
  - `fixed weight` (value and unit);
  - `random weight` (each package weighed);
  - `count`, optionally with a weight: 101.7(o) allows a dual declaration of weight
    plus count [read].
- **Open:** goods priced by count whose weight varies by piece.
  - **The form 101.7 plainly allows** is the actual weight of each package as a
    random package, with the count, e.g. "2 PIECES, NET WT 0.53 LB" (101.7(j)(2) and
    (o)) [read]. That needs the package weighed when it is labelled, so it needs a
    scale's reading at the station.
  - **Whether a stated minimum weight is acceptable is not settled.** 101.7 bars
    only qualifying terms that exaggerate (101.7(f)), and requires an accurate
    statement (101.7(q)) [read]. NIST Handbook 130's packaging regulation, as states
    adopt it, may bar "minimum" outright; not yet read.
  - **Until it is settled,** such an item must carry its actual weight or be refused.

## Claims

Claims come from a **fixed list of terms defined in the rule pack**, each with the
conditions under which it may be made (e.g. "sugar free", "no added sugar",
"reduced sugar" and "no salt added" in 101.60 and 101.61) [not re-read].

- **Each claim on a product records the term and where it came from**: the name as
  sold, or the maker's own labeling.
- **The pack flags a term it does not define.** A name as sold can say "sugar free"
  where the maker's label says "no sugar added", or use a term FDA does not define at
  all, and free text would carry either onto the label unchecked.
- **Claims change what the panel may omit and whether its exemptions apply**
  (101.9(j)) [not re-read].

## Sources and snapshots

- **Adapters** read one source and map its columns to the model. Today's `columns` map
  and `facts` join become configuration for the CSV adapter, and existing
  configurations keep working.
- **Typical sources:**
  - a register's own database (read-only) for item numbers, names, prices,
    departments and alternate barcodes;
  - a facts table for statements and nutrition;
  - at most a one-time seed from a previous label program.

  A web shop is usually a consumer of this data, not a source.
- **Planned adapters, in order:** CSV (exists), Excel, SQL (a read-only query), JSON.
  For comparison, BarTender reads text, Excel and ODBC (and from 2021 JSON, Google
  Sheets and QuickBooks Online); NiceLabel reads text, Excel, Access, SQL Server and
  MySQL, and anything else over OLE DB or ODBC.
- **Import** runs a site's adapters, checks the result against the model, and writes a
  **snapshot**: one immutable file holding the whole model for the site, named by a
  hash of its content. The preflight compares it with the previous snapshot and lists
  what changed.
- **The station prints from the newest snapshot that passed its checks.** A source
  that is down, half-edited or wrong does not reach the counter until it has been
  imported and checked.
- **Format: JSON files, one per import.** A few thousand products fit comfortably in a
  file, and JSON can be read by eye and diffed, with no new dependency and no schema
  migrations. *Ruled out for now:* SQLite. It is queryable and transactional, but
  nothing yet needs that. Revisit if the print log or queries outgrow files.

## Rule packs

A rule pack is the law for one jurisdiction or one law, as versioned data with a
citation on every value. It is shipped with the program, not edited by users, and
tests pin each value to its citation. State law counts as "US" under D1.

**`us-fda`, first version.** It holds what the code holds today, then moves it out of
the code:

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
- **Later:**
  - the Nutrition Facts panel: rounding, daily values, serving sizes, formats;
  - the claim terms and their conditions;
  - assortments, whose panels may be per component or composite (101.9(h)(1) and
    (h)(3)) [not re-read];
  - products whose nutrition is computed from a recipe and a nutrient database rather
    than a finished-product sheet (101.9(g)(8)) [not re-read].

**`us-ca-prop65`, later.** California's Proposition 65 warning is a per-product
decision, not a free warning string. Its wording depends on the form used (full or
short) and the chemical named, and OEHHA's rules for the short form have been amended
with a future effective date [not re-read].

**Not yet assessed:** USDA's country-of-origin labeling (7 CFR 65), which covers
peanuts, pecans and macadamia nuts sold by retailers subject to PACA. Whether it
applies is a per-site question [not re-read].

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

Where the law lets the labeler choose, the choice is a site setting, recorded with the
pack version so a label can say which choices it was drawn under:
- whether to print the metric net quantity, and how to round it;
- advisory ("may contain") wording;
- for the panel, which permitted way to show a trace amount, and the basis for
  percent daily value (to be confirmed when its rules are written down).

## Barcodes and item codes

A separate design, after this one. It covers:
- GTIN check-digit validation;
- price-embedded random-weight codes;
- GS1-128 and GS1 DataBar;
- GS1 DataMatrix and GS1 Digital Link QR codes.

GS1 US's "Sunrise 2027" targets retail scanners being able to read 2D codes by the
end of 2027. GS1 calls it a readiness milestone, not a mandate, and linear barcodes
stay.

## Open questions

1. **Package areas** are often unknown at first: nobody has measured the bags. The
   model reports what it cannot check until they are recorded.
2. **Count-priced goods whose weight varies:** see *Net quantity*.
3. **Random weight:** what NIST Handbook 130's Uniform Packaging and Labeling
   Regulation, as states adopt it, requires on a random-weight label, and whether it
   requires a metric statement. Not yet read.
4. **Nutrients:** the vocabulary, and its mapping to GS1's nutrient type codes. Not yet
   checked.
5. **Field names** beyond allergens, against GS1's Global Data Model. Not yet checked.

Settled by the review: product ids are opaque, packages are keyed by container type,
and claims are a fixed list.

## Migration

Existing configurations keep working:
- the item list's `columns` and the `facts` join become CSV adapter configuration;
- `minLetterHeight` and `minLetterHeightField` stay as raise-only overrides;
- designs are unchanged, except that the net-quantity line moves from each design's
  `weightFormats` to the rule pack.

Code changes start after review, in this order:
1. the snapshot and the CSV adapter;
2. the `us-fda` pack holding today's rules and composing the net-quantity statement;
3. packages;
4. product versions and claims.
