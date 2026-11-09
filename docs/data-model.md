# Data model

**Status: proposed, 2026-11-09.** For review by the first site before any code
changes; nothing here is built yet. [`README.md`](../README.md) describes what is built.
Settled decisions are in [`decisions.md`](decisions.md).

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

## Entities

### Product: what the food is

| Field | What | Notes |
|---|---|---|
| `id` | the site's stable key for the food | issued by the site; see open question 1 |
| `name` | statement of identity | 21 CFR 101.3 |
| `ingredients` | the ingredient statement, as it prints | 101.4 |
| `allergens` | a list of `{ allergen, containment, detail }` and the statement as it prints | see below |
| `warnings` | other required or chosen statements, as they print | |
| `nutrition` | `{ basis, servingGrams?, precision, source, values }` | see below |
| `raccCategory` | the product category from 101.12(b), Table 2 | serving size [not re-read] |
| `form` | `discrete { unitGrams }` or `bulk { measure, gramsPerMeasure }` | serving size and household measure [not re-read] |
| `claims` | nutrient content and other claims made for the product | claims change what the panel may omit and whether exemptions apply [not re-read] |
| `version`, `status`, `effective` | which version is current, and from when | today's `status` column, generalised |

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
- `values` maps a nutrient to an amount and unit. The nutrient vocabulary is open
  question 5.

### Item: what is sold, where

| Field | What |
|---|---|
| `site` | the store or station group selling it |
| `code`, `codeType` | the item number: a register's PLU or item code, or a GTIN |
| `product` | the product's `id` |
| `name` | the name as sold, where it differs from the product's, e.g. a register's short name |
| `price`, `pricing` | `each`, `by weight` (price per unit of weight) or `fixed weight` |
| `netQuantity` | `{ value, unit }`, or `random weight` |
| `package` | the package's `id` |
| `design` | the label design for this item |

### Package: what it goes in

| Field | What | Why |
|---|---|---|
| `id`, `stock` | the package and the label stock used on it | |
| `principalDisplayPanelArea` | square inches | sets the net quantity's minimum height, 21 CFR 101.7(i) [read] |
| `labelableArea` | square inches of the whole package available for labeling | sets which Nutrition Facts formats and small-package rules apply [not re-read] |

Today the net quantity's minimum height is a per-product field someone has to work
out (`minLetterHeightField`). With the panel area on the package, the rule pack works
it out.

### Site

| Field | What |
|---|---|
| `id`, `name` | |
| `packedBy` | name and place of business, 21 CFR 101.5 [not re-read] |
| `rulePack` | which rule pack applies; only `us-fda` for now (D1) |
| policy settings | see below |

### Print record

When, which station, item, quantity, pack date or lot code, and **which snapshot,
rule-pack version and design version** produced the label, and on which printer. That
answers "what exactly did we print that day" for a recall. For foods on FDA's Food
Traceability List, FSMA 204 asks for traceability lot codes; FDA will not enforce it
before July 20, 2028 [not re-read].

## Sources and snapshots

- **Adapters** read one source and map its columns to the model. Today's `columns` map
  and `facts` join become configuration for the CSV adapter, and existing
  configurations keep working.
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

A rule pack is the law for one jurisdiction, as versioned data with a citation on
every value. It is shipped with the program, not edited by users, and tests pin each
value to its citation.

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
  - set apart from other text by space tied to the lettering's height and width
    (101.7(f)).
- **Later:** the Nutrition Facts panel, covering rounding, daily values, serving
  sizes and formats.

Every label records the pack and version it was checked against. A new pack version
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

Where the law lets the labeler choose, the choice is a site setting. It is recorded
with the pack version, so a label can say which choices it was drawn under. Examples
for the panel, to be confirmed when its rules are written down:
- which permitted way to show a trace amount;
- the basis for percent daily value.

Advisory ("may contain") wording is also a setting.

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

1. **Product ids:** who issues them, and do they stay stable across sources?
2. **Package areas:** measured per container by the site, or carried on the stock?
3. **Claims:** free text, or a list drawn from FDA's claim rules (101.13 and
   101.54-101.69) [not re-read]?
4. **Random weight:** how the weight and price arrive (a scale, or the register), and
   what NIST Handbook 130's Uniform Packaging and Labeling Regulation, as states adopt
   it, requires on a random-weight label. Not yet read.
5. **Nutrients:** the vocabulary, and its mapping to GS1's nutrient type codes. Not yet
   checked.
6. **Field names** beyond allergens, against GS1's Global Data Model. Not yet checked.

## Migration

Existing configurations keep working:
- the item list's `columns` and the `facts` join become CSV adapter configuration;
- `minLetterHeight` and `minLetterHeightField` stay as raise-only overrides;
- designs are unchanged.

Code changes start after review: the snapshot and the CSV adapter first, then the
`us-fda` pack holding today's rules, then packages.
