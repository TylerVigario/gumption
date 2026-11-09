# Decisions

Each entry says what was decided, why, what was ruled out, and what would reopen it,
so that it is not argued again from scratch. Proposals that are not yet decided live
in the design they belong to (for data, [`data-model.md`](data-model.md)), not here.

## D1. United States only, for now

*Decided 2026-11-09 by Tyler Vigario.*

Gumption implements US food labeling rules only: FDA's, under 21 CFR 101. State rules
on packaging and labeling (NIST Handbook 130, as each state adopts it) are part of
"US" and are **not yet implemented**.

The rules are to be held as **versioned, cited data in a rule pack** rather than as
constants in code (proposed in [`data-model.md`](data-model.md#rule-packs)). Another
jurisdiction is then a new pack and its tests, not a rewrite.

- **Why:** no user outside the US yet, and no way here to check another country's
  rules against a printed label. The rule-pack seam costs little now and a great deal
  once US rules are spread through the code.
- **Ruled out:** leaving the US rules as constants, which is how they are today:
  every later jurisdiction would start with finding them all. Also ruled out:
  building the EU or Canada now, with no user and nothing to verify against.
- **Reopen when:** a site outside the US wants to use Gumption. How the EU and Canada
  differ is noted in [`data-model.md`](data-model.md#rule-packs).

## D2. Windows only, for now

*Decided 2026-11-09 by Tyler Vigario.*

The apps are Windows desktop programs: .NET 10 and WPF, built and opened in Visual
Studio.

- **Why:** the legal-size check is verified against WPF's text layout and font
  resolution, because it measures the glyphs as they are laid out. The label stations
  Gumption is built against run Windows.
- **What a port would cost:** more than a new interface. Every legal-size
  measurement would have to be verified again on the new text engine, because the
  floor is measured from the glyphs that engine lays out.
- **Ruled out for now:** a cross-platform toolkit (Avalonia, or Skia directly), a web
  app, and MAUI. Each means that re-verification, with no site asking for it.
- **Reopen when:** a site without Windows wants to use Gumption.
