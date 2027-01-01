# Gumption

Free label software for any label printer, licensed **AGPL-3.0-or-later**. Read
`README.md`, and the guide in `docs/` for what you are changing, before doing anything
substantive.

A site's own instructions -- who drives, which data and shares may be read, what is
confidential -- belong in a git-ignored `CLAUDE.local.md` beside this file, which Claude
Code loads after it. **Nothing about a particular site goes in this file**: it ships.

## What the product is

- **It belongs to no one site.** No business's name, people, stores, data or rules in
  the program's names, UI strings, defaults, comments or tests. Anything site-specific
  is that site's configuration, kept outside this repository. Branding is
  configuration (`branding` in `gumption.jsonc`), not a foundation.
- **The starter in `config/` must work for anyone**: it loads without an error, its
  guided setup asks only what a business must answer itself (its products, who packed
  them, its printer), and with the made-up sample products chosen there it prints every
  product on every design. Tests hold it to that.
- **Tests run on made-up data**: `tests/Gumption.Core.Tests/Fixtures/two-stores` (two
  fictional stores sharing a facts table) and fonts that ship with every Windows
  install. A test that needs a site's real files is a test that cannot ship.
- **Licence: AGPL-3.0-or-later.** New dependencies must be AGPL-compatible, and one
  that ships gets its notice in `THIRD-PARTY-NOTICES.txt`, with its licence's text if
  the file has none yet; a test fails until it does.

## How it is built

- **The software takes any design and any label size.** The designs in `config/designs`
  are a starting point, not the product. Make sure any layout can be built, checked and
  printed rather than polishing one.
- **An unknown becomes a setting**, with a documented default, a validation, and a line
  in the preflight report. Never bake a guess in, and never let an open question stop
  the build when a setting would carry it.
- **A choice the law leaves to the labeler has no default** (Tyler, 2026-11-09: no
  assumptions; the projects are "universal in adoption"). Where it is how a label
  reads, such as how pounds are written or whether grams are printed, it is the
  design's, like its fonts (D4). The configuration warns while one is unmade, and a
  label that needs it is refused, naming the options.
- **The 1/16" floor is not a setting.** Configuration may move, resize or refont a
  regulated zone and may *raise* its minimum (net quantity); nothing may lower it or
  shrink text below it. If a layout does not fit, the label is refused and the
  preflight says so.
- **Touch first.** Gumption runs on touchscreen monitors: targets of 48 px and more,
  finger scrolling, on-screen keypads instead of relying on the Windows touch keyboard,
  segmented choices rather than small drop-downs.
- **Any display, either way up (D9).** Screens lay themselves out for their window, from
  800 x 552 DIPs up, landscape or portrait; nothing assumes one resolution. Check new UI
  with UI automation and screenshots at several sizes before calling it done: at least
  800 x 552, 1024 x 720, a portrait size and a large monitor. The scripts are in
  `tools/ui`, and its README says how. The Design screen serves a
  desk as well as the station (D6). Give a list's items a `ToString` that says what the
  list shows, or a screen reader names them by their type; give a field the label beside
  it with `AutomationProperties.LabeledBy`, or a `Name` when it has none, as a test
  requires. Word a label, heading or button as what it is ("Station name", "Other
  rules"), never with "its": each is read alone, by a person scanning and by a screen
  reader, and a test holds them to it. What stops something or needs a look is a `Notice`,
  which draws the mark that goes with its color and says itself; in a box where it stands
  alone (D63). Any other message that comes up is said with `Announce.Changes`, a picture
  has a `Name`, and a screen's title and parts are headings (D55). A color is named from
  `Palette.xaml` with `DynamicResource`, never written into a screen, so that contrast
  themes and a site's accent reach it (D56). A size of text is named from `TextSizes.xaml`
  the same way, and what holds words has a least height, never a fixed one, so that Windows'
  text size reaches it: look at a new screen with `--textSize 225` at 800 x 552 (D57). Scan
  a new screen with `tools/Gumption.Accessibility` (Axe.Windows).
- **What a screen decides is tested without it.** The station's session and view models
  are tested headless in `tests/Gumption.Station.Tests`, with a clock the test sets; a
  behaviour seen only by running the app belongs there as a test.
- **Latest Microsoft standards, openable in Visual Studio 2026:** .NET 10, `.slnx`,
  `Directory.Build.props` and central package management, the Generic Host, the MVVM
  Toolkit, xunit.v3 on Microsoft.Testing.Platform. Before calling a change done, build
  it with Visual Studio's MSBuild as well as `dotnet`, and look at the rendered output --
  `tools/Gumption.Preflight --render` writes the labels as PNGs; on the starter, whose
  station has no list until its setup, add `--products config/sample/products.csv`.
- **A printable document is made with press** (D5), vendored at `third_party/press` at a
  release; its `README.md` there is the guide, for that version. From the repository's
  root, `sh third_party/press/tools/build.sh --tz UTC <doc>.typ` writes
  `print/<same path>.pdf`, stamped and audited, and an audit finding fails the build. UTC
  because Gumption's documents are read anywhere. Look at the pages before calling one
  done. A site's document goes in `local/` and builds the same way.

## How to work here

- **Distinguish what you verified from what you assume, and say which is which.** A
  confident unverified claim is treated as a lie.
- **Correct what has gone stale rather than layering around it.** A document that is
  80% right is more dangerous than one that is obviously old, because it is trusted.
- **Record the why, and what was ruled out.** A decision without its rejected
  alternatives gets re-litigated.
- **Keep a fact in one file, not two.** Duplicated passages drift, and the stale copy is
  the one that gets trusted.
- **Committing locally is fine. Pushing and opening a PR are separate decisions** --
  ask for each.

## Working on Windows

- **Write files with backslashes through Write/Edit, not shell heredocs.** The Bash tool
  mangles backslashes in heredocs; it has produced a wrong `PublishDir`, a broken JSON
  escape and a directory named `........outpublishwin-x86`. Longer scripts go in a file
  and run with `python -I`.
- **XML comments cannot contain `--`.** MSBuild refuses the whole file, and restore
  fails with an unhelpful message.
- **WPF projects get no implicit `System.IO`** (because of `System.Windows.Shapes.Path`);
  each project adds it back with `<Using Include="System.IO" />`.
- **press 0.10.0 cannot find Git 2.56's time zones**, which moved to
  `/ucrt64/share/zoneinfo`, and so refuses `--tz`. Build with
  `TZDIR=/ucrt64/share/zoneinfo` set, as its message says.

## Where state lives

| File | What |
|---|---|
| `README.md` | what Gumption is and does, its status in short, how to install and start it, and where the rest is |
| `docs/installing.md`, `sites-and-stations.md`, `designs.md`, `product-data.md`, `station.md`, `building.md` | the guides: how Gumption is installed, set up, designed for, fed and run, and how it is built and laid out. When behaviour changes, its guide changes with it |
| `docs/not-proven.md` | what has run outside the tests, where and when, and what has not |
| `docs/images/` | the README's screenshots, of the starter with its made-up sample; its README says how to take them again |
| `docs/decisions.md` | settled decisions: what, why, what was ruled out, what would reopen it |
| `docs/data-model.md` | the proposed data model; proposals live in their design, not in `decisions.md` |
| `.github/` | how to contribute and report a vulnerability, the issue and pull request templates, CI and its `actions.lock`, Dependabot, and the git hooks the build switches on |
| `.github/rulesets/` | what protects `main` and the tags, as the payloads applied with `gh api`; its README says how to apply, compare and prove them, and which settings are set by hand |
| `config/gumption.jsonc` | the starter configuration: what the whole site shares, set once (branding, the PIN, the default station, sharing, updates) -- hand-edited, comments kept |
| `config/stations/` | the starter's station: its printer, product list and values, one JSON file per station, written by Stations and the guided setup (D14, D15) |
| `config/designs/` | the starter's stocks and designs, one JSON file each, written by the Design screen |
| `assets/mark/` | Gumption's own mark (D13), and its icon, `gumption.ico`, made from the SVGs by `tools/mark/icon.ps1`, never by hand; a site's `branding` does not replace it |
| `starter\` beside `Gumption.exe` | the starter as shipped; nothing edits it there (D7) |
| `%LocalAppData%\Gumption\` | Gumption installed for one account (D11): the program in `current\`, which an update replaces whole, Velopack's `Update.exe`, and the packages it downloaded. Installed by the MSI for the whole computer, the same under Program Files |
| `C:\ProgramData\Gumption\gumption.jsonc`, `stations\`, `designs\` | a machine's site, copied from the starter on first run; what the station and Design screen use without `--config` |
| `tests/Gumption.Core.Tests/Fixtures/` | the made-up data the tests run on |
| `C:\ProgramData\Gumption\settings.json` | a computer's own settings (what it is for, its printer, alignment, PIN, the shared site it follows, and its item database's password; passwords encrypted for the machine), written by its guided setup and its Settings and Sharing screens, and the database password by the product list panel |
| `C:\ProgramData\Gumption\settings-kept\` | the copy kept of `settings.json`, which puts it back when it is damaged, and the damaged files put aside (D62); never published with a site |
| `C:\ProgramData\Gumption\shared\` | a station following a shared site (D8): `sites\` its installed copy and the one before, never edited; `state.json` what it has and when it last checked; `work\` the working copy that the Design screen and Stations edit, each publishing what was changed on it (D73), and `work.json` what was published of each file; `history\` the designs of earlier publishes, once looked at (D44) |
| `fonts\` in a site's folder | the site's own fonts (D49), added on the Design screen and published with it; WPF reads copies of them in `%TEMP%\Gumption\fonts\`, a folder for each set of files, made again if cleared |
| `C:\ProgramData\Gumption\items\<station>\`, `facts\<station>\` | a station's offline copies of its item list and of its facts: the current file and the one before, and `current.json` |
| `C:\ProgramData\Gumption\runs\<station>.json` | the runs saved by name at a station (D40), written by the station screen |
| `C:\ProgramData\Gumption\orders-printed\<station>.json` | which rows of the orders waiting in a station's folder have printed (D42) |
| `C:\ProgramData\Gumption\columns-shown\<station>.json` | the columns chosen for this computer's list with Columns, beside its search (D76) |
| `C:\ProgramData\Gumption\logs\` | Gumption's own log, `gumption-<yyyymmdd>.log`, a file a day kept 90 days, each run starting with its build; beside the settings file wherever `--settings` puts it. A site's print log is often here too |
| `third_party/press/` | press, the document kit, at a release; replaced whole by its installer, never edited here |
| `third_party/noto-sans/`, `fonts\` beside `Gumption.exe` | Gumption's own fonts (D16), Noto Sans at a release, unmodified: its README says from where. The program holds each file's hash and refuses a file that differs, so moving to another release means changing the hashes in `GumptionFonts` too; a test fails until they agree |
| `third_party/gs1-syntax-dictionary/` | GS1's list of application identifiers (D35) at a release, unmodified, built into `Gumption.Core.dll`: its README says from where and how to move it |
| `third_party/larder-snapshot/` | the format of the file Larder makes for a store (D84), and its example, which the tests read: its README says what to do when the format changes. Nothing of it ships |
| `third_party/velopack/` | the notices of what Velopack's executables are built from, and of the WiX Toolset's parts of the MSI (D11), written by `tools/notices/velopack.ps1` when Velopack's version moves, never by hand |
| `CHANGELOG.md`, `ReleasedVersion` in `Directory.Build.props` | what each release changed, and the last release's version, written by the release workflow when it records a release (D12), never by hand |
| `out\site\` | what a run of Gumption from this source tree uses: a copy of the starter, made the first time, so trying Gumption never changes `config\` (D7); delete it to start again; git-ignored |
| `print/` | documents built by press; git-ignored |
| `CLAUDE.local.md` | a site's working instructions; git-ignored |
| `local/` | anything site-specific on this machine; git-ignored |
