# The snapshot: a site's finished labels

A label program such as Gumption prints from one JSON file for each site. The file says what every
label there says: the words in full, and the figures and facts behind them. How a label looks is the
label program's.

- `example.json`: a made-up store that has every part and every state.
- `schema.json`: the JSON Schema.

The format is `larder.snapshot/1`. It may still change, as no release of a label program reads it
yet. Once one does, a change that the release would misread is a new version.

Section numbers below are of 21 CFR, unless they say otherwise.

## Who decides what

| Larder                                                     | The label program                                       |
| ---------------------------------------------------------- | ------------------------------------------------------- |
| every word and figure about the food                       | the panel's layout, from the package and what fits      |
| which nutrients are declared, and which are left out       | the short forms that FDA lists for that layout          |
| which columns a panel has, and the servings                | type sizes, letter heights, bold lines, rules and boxes |
| which statements there are, and how the law has them print | where things go, within what the law asks               |
| whether each part is approved                              | the net quantity, and the company's name and address    |
| how big the package is, once somebody has measured it      | which space on the package the panel gets               |

## How old a file is

`madeAt` is the moment the facts were read: everything in the file was so then. Each time the file is made it is
new, even if nothing else has changed. Without that, a file that nobody makes any more would look current for ever,
and a new stop would never reach the station.

- **A station goes by the file's age.** It warns when the file is old, and then holds its labels. When it does
  each is the store's setting, and the file says nothing of it. Reading the same file again doesn't make it newer.
- **A file copied by hand** ages like any other, as a stop can be missing from it just the same.
- **A new `madeAt` by itself is no change** to the labels. Whatever compares two files leaves it out.
- **Whoever makes the file** writes it under another name in the same folder, and then renames it over the old one,
  so that no station reads half a file.

## Finding what prints

1. **The item.** Look the item number up as text, zeros and all. Of several entries, take the one with
   the latest `from` that isn't after the day. No entry: the item isn't listed. `product` is null: it is
   no product here, such as a gift card. Say which of the two it is.
2. **The stops.** A stop that covers the version refuses its labels, whatever is ready, for as long as it is
   in the file. `since` only tells staff how long that has been. It refuses shelf tags too, unless
   `shelfTags` is `allowed`.
3. **The version.** An item's own `version` if it has one, and never another in its place. Otherwise the newest whose `from` isn't after
   the day the food is packed. While stock of two versions may be on hand, ask which is being packed;
   `differs` and `marks` say how to tell. A `from` of null means that nobody knows the day, so
   ask whenever there is another version to choose.
4. **The parts.** `front`, which has the name and the claims; `statements`; and the one of `panels` whose
   `contents` are the item's. Each is approved by itself, and a label needs only those its design prints.
5. **Not ready.** Show every reason. If the version is a new recipe, the version before it still prints. If
   it is a correction, nothing prints, as the version before it was wrong and isn't in the file.

**The panel has to be for the package in hand.** Compare its `contents` with the net quantity on the
label as weights, so that 16 oz is 1 lb, and refuse the label if they differ. Between ounces and grams, convert to the finer of
the two and take the figure rounded or cut off: a packer may round a converted weight down (NIST Handbook 130, Uniform
Packaging and Labeling Regulation, 6.13), so 1 lb is 454 g or 453 g. A count without a
`measure` is compared by the count alone. No version has two panels for the same contents. The number of servings,
and whether a column for the whole container is needed, follow from it (101.9(b)(6), (8) and (12)). An item
whose `contents` are `unknown` has its statements and no panel, so a design with a panel is refused.

## How big the package is

An item's `package` has up to two areas, in square inches, as FDA's limits are. Each is of the package, never of
the label on it. They are on the item and not beside its `contents`, as two packages of the same weight can differ in size.

- **`labelingSquareInches`** is the whole surface that could bear labeling. The ends of cans, the shoulders, necks and
  caps of bottles and jars, folded flaps, and a clear window don't count, unless there is labeling on them. Space that
  a picture or a design takes up does (FDA's Food Labeling Guide, L8, L131 and L134). With 40 or less the package is a
  small one, which may have the displays and short forms below (101.9(j)(13)(ii)). With less than 12 it may go without
  a panel, if nothing else on the label or in advertising is about nutrition (101.9(j)(13)(i)).
- **`frontSquareInches`** is the area of the principal display panel, as 101.1 has it: the whole side of a box, 40% of the
  height times the distance around a can or a jar, and 40% of the surface of any other shape, or all of an obvious
  front such as a lid. It sets how tall the letters of the net quantity are, and with 5 or less those may be anywhere
  on the front (101.7(f) and (i)). A clear window counts here, so the front can be the larger of the two.

An area that was measured in another unit is rounded up to a hundredth, as the law asks more of a larger package.

**An area that is left out** hasn't been measured. A label program that has a size of its own goes by that until then.
Where it also has one for that item, it refuses a label if the two fall on different sides of one of the law's limits,
as one of them is of another package. A size that it has for a whole label design is the largest package the design
goes on, so only a larger item disagrees with it.

**A panel is left out for a small package** only if every item with those `contents` has less than 12 square inches.
Otherwise the panel is in the file, and the small package may print it too.

USDA measures a small package by its whole surface (7 CFR 66.1). That area isn't here, as the words of
its disclosure don't depend on it.

## What a part's state means

- `ready`: somebody approved it. `hash` stands for what they approved, and is only ever compared. An approval
  of one part says nothing of another.
- The front is approved against the ingredients and figures behind it. When one of those changes, Larder sends
  the front as `not_ready`, with the reason `not_approved`, until somebody approves it again.
- A claim that nobody has confirmed holds every part, so each has the reason `claim_unconfirmed`.
- `not_ready`: it has reasons and no words, so none can print by mistake.
- `not_needed`, for a panel: the food is exempt, and `because` and `says` tell why. Nutrition information
  anywhere on the label ends most exemptions (101.9(j)), so a design that adds any is refused.
  `contact` prints on a small package that has no panel (101.9(j)(13)(i)(A)).

Nothing is left for a reader to guess. An empty list means that somebody looked and there is none, and
null means that the law asks for none here. Whatever nobody has said is a reason in `not_ready`.

## Statements

- **Each says how the law has it print:** `bold` is the words it begins with that must be bold, `boxed`
  that it must be in a box, and `place` where it must be. So a statement of a kind the label program has
  never heard of still prints, and prints rightly. It is never skipped: if the design has no place for
  it, the label is refused, and the refusal names it.
- **The ingredients have no heading.** It is the design's.
- **`identity.beside` and a claim's `beside`** go right beside those words wherever they print, with nothing
  in between (101.13(h)(4)(ii), 101.22(i)(3)). The sizes are in 101.13(h)(4)(i) and 101.22(i).
- **`notNeeded`** says that the food needs no list of ingredients, which isn't the same as not having one yet.
- **`disclosures`** has an answer for each of the site's `disclosureRules`, such as the bioengineered food
  disclosure (7 CFR part 66) or a state's warnings. `unknown` means that nobody has said, and isn't `no`, so the
  label program tells staff. It doesn't stop the label: only a part's state does. A disclosure that a label has to
  wait for comes as `not_ready`, with the reason `disclosure_unanswered`. The bioengineered food disclosure is one:
  USDA presumes that a food on its list, or made from one, is bioengineered unless records show otherwise.
- **`allergens` and `cleared`** are for checking the words, and don't print. An allergen's name that the label
  program doesn't know counts as an allergen.
- Words come in normal letter case. Capitals are the design's, except where the words already have them.

## The panel

The panel has no layout. It has the words in full, so a standard panel can be drawn from it as it is, and
a code for each nutrient, so the program knows which short form stands for which words.

**The layout is the label program's to choose,** by how big the package is and what fits:

- The tabular display is for a package without about 3 inches of continuous height (101.9(d)(11)(iii)), and
  for small packages (101.9(j)(13)(ii)(A)).
- The linear display is for a small package only, and only if the tabular one doesn't fit (the same).
- Short forms such as `Total carb.` are those listed in 101.9(j)(13)(ii)(B), only where it allows them, and
  the headings as FDA's own sample of that display has them.
- On a small package in one of those two displays the footnote may be left out (101.9(j)(13)(i)), and so
  may a column for the container or for one unit (101.9(b)(12)(i)(A), and (b)(2)(i)(D), which follows it). Any other
  column stays. On a simplified panel the same goes for its `% DV = % Daily Value` line, and not for `notSignificant`,
  which (f)(4) asks for.

Nothing else may be left out or put another way, and no figure is worked out again.

- **`columns`** has one or more. Every line has a value for each, in their order, and null where a column has
  nothing. What a column is for is in `per`.
- **A value** has its words, such as `less than 1g`, and the same as a figure. `dailyValue` is the percent as
  it prints, without its sign, and null where none prints.
- **`lead`** comes before the amount, and the amount before the name: `Includes 2g Added Sugars`. With several
  columns the amounts go in those, and the line is `Includes Added Sugars`.
- **`notSignificant`** lists what is left out. Every required nutrient is either on the panel or in this list.
- **Several foods in a package** are columns too. Each has its own name, servings and serving size.

## What a label program does with what it doesn't know

- A member it doesn't know: it carries on. Whoever makes a file can't add one, as the schema refuses it.
- A state it doesn't know: the part isn't ready.
- A kind of statement it doesn't know: it prints, as above.
- Another format or version: it refuses the file, and says which it reads.

## Not in it yet

The voluntary lines for calories from saturated fat and for beta-carotene, a second language, and the
bioengineered disclosure as a symbol, a link or a text message. Its words are allowed for any package
(7 CFR 66.100(b)). Country of origin can be one of the `disclosureRules`; the example has none.
