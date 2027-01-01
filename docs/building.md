# Building and the source

Open `Gumption.slnx` in Visual Studio 2026, or:

```
dotnet build                                              # whole solution
dotnet test --solution Gumption.slnx                      # Microsoft.Testing.Platform
dotnet run --project src/Gumption.Station                 # Gumption at the counter, on a copy of the starter in out\site\
dotnet run --project src/Gumption.Station -- --config <path> --station <id>
dotnet run --project src/Gumption.Station -- --design     # the Design screen alone, as on a computer for designing
dotnet run --project src/Gumption.Station -- --design --config config\gumption.jsonc   # change the starter itself
dotnet run --project src/Gumption.Station -- --contrast "C:\Windows\Resources\Ease of Access Themes\hcblack.theme"   # in a contrast theme's colors
dotnet run --project src/Gumption.Station -- --textSize 225   # with text as large as Windows' setting goes
dotnet run --project tools/Gumption.Preflight -- --render --products config/sample/products.csv   # the starter's station design with the made-up sample: CSV report + PNGs in out/
dotnet run --project tools/Gumption.Preflight -- --config <path> --template <id>
dotnet run --project tools/Gumption.Preflight -- --config <path> --station <id> --propose-keys <store>   # another store's keys rows for this station's unlisted codes, to check
dotnet run --project tools/Gumption.Preflight -- --printers   # this machine's printers and routes
dotnet run --project tools/Gumption.Preflight -- --print-to "<queue>" --test-pattern
dotnet run --project tools/Gumption.Preflight -- --export-rule out/fit-rule.json   # the fit rule as data
dotnet publish src/Gumption.Station -p:PublishProfile=station-win-x86   # self-contained, out/publish/
dotnet tool restore                                       # vpk, Velopack's packager, at .config/dotnet-tools.json's version
dotnet vpk pack -u Gumption -v <version> -p out/publish/win-x86 -e Gumption.exe -r win-x86 --msi --instLocation PerMachine -o out/velopack
```

`<version>` is the build's, as MinVer gives it (D10), so the installed Gumption and its
updater agree on which is newer.

## What is built

| Project | What |
|---|---|
| `src/Gumption.Typography` | the 21 CFR 101.2(c) type-size engine: per-face floors from the font files, refuse-don't-shrink fitting; whether a face is the one named, and Gumption's own fonts with the hash of each (D16); and the `us-fda` rule pack, the printing rules as cited data (`Rules/us-fda.json`) |
| `src/Gumption.Core` | the design model (stocks, templates, elements) with unit-explicit lengths, its validator, and the design files; the item list and facts join, through item-source and facts-source interfaces; the station's offline copies of the items and the facts; field formatting; the WPF renderer to 1-bit printer dots at any size and resolution; barcodes in whole-dot modules; the preflight report; the printer languages and routes; the print log; shared sites (D8): snapshots, the station's copy, publishing, and the folder, web, WebDAV, S3, SFTP and FTP locations |
| `src/Gumption.Station` | Gumption itself, `Gumption.exe`, one program (D6), for touch on any display from 800 x 552 DIPs (D9). The station screen: search with an on-screen keyboard, preflight status per product, design switch, preview over the stock artwork, quantity keypad, print, the guided setup that a station not yet ready opens into (D15), and the menu (D15): Set up this station, Settings, Stations, Design, Reload, About, Close Gumption. Stations, each station's name, default design, product list, columns, rules and values (D14, D17), in five sections that each say their problems (D18), from the menu or the Design screen. The Design screen: label sizes and designs; drag, resize and nudge elements; every property editable with units; live preview for any station, with its products and values, at its printer's dpi; validation as you go; a check of every product against the design; a test print. The Sharing screen. About, with Gumption's updates, which installs a newer Gumption through Velopack (D11), and the status bar's notice that one waits. Generic Host + MVVM Toolkit |
| `tools/Gumption.Preflight` | every product against its design, as a CSV report and a summary that says how large an element must be to fit them (D67), optionally a PNG and printer job per label; `--products` checks a list in place of a station's own; `--settings` checks the station a computer runs as the way it prints there, with its printer, its list and the database password it keeps; `--propose-keys` writes another store's keys rows for a station's unlisted codes, for a person to check (D20); printer listing and test printing; `--export-rule` writes the fit rule as JSON for other tools |
| `tools/ui` | PowerShell scripts that drive a running Gumption through UI Automation, read its screens, capture them, and audit a window's touch targets across screen sizes (D9), and that run a check on a desktop of its own, where a dialog cannot take the keyboard; its README says how |
| `tools/release` | how a release is made (D12): `build.ps1` builds a release's files from a commit, the same bytes on any machine; `msi.ps1` takes out what Velopack's MSI would take from the moment; `cliff.toml` is how the release decides its version and writes `CHANGELOG.md`. `.github/workflows/release.yml` runs them |
| `tools/audit` | the vulnerability audit, CI's and the release's: every known vulnerability in the packages Gumption restores, or its test servers install, fails it until the package is updated or `set-aside.jsonc` sets the advisory aside with a reason and a date; its README says why and what to do |
| `tools/test-servers` | real FTP, SFTP, WebDAV and S3 servers, started on this computer for the tests of sharing a site; CI starts them on every run, and its README says how to by hand |
| `tools/Gumption.Accessibility` | Microsoft's Axe.Windows rules, the automated checks of Accessibility Insights for Windows, run against a running Gumption's window; `tools/ui`'s README says how. A development tool: nothing of it ships |
| `assets/mark`, `tools/mark` | Gumption's mark (D13): the SVGs, and the icon `Gumption.exe` and Setup carry, which `tools/mark/icon.ps1` makes from them; its README says what each file is |
| `tests/` | the compliance guards; configuration validation; what makes a station ready to print (D15); the data join; formatting; rendering at other sizes and resolutions; every barcode symbology read back by an independent decoder; designs surviving a save byte for byte; stations as files, and the one change Gumption makes to `gumption.jsonc` taking out only the station, its comments and a comma; each printer language's byte layout; network and driver printing; publishing and following a shared site, conflicts, tampered snapshots, and each location against a stand-in server; the machine folder every account may change. `Gumption.Station.Tests` tests the station without a window: loading what another program installed, holding labels and letting them go, what the screen calls a hold, a print whose log cannot be written, the menu and a Close Gumption that waits for a print, the guided setup step by step (what Next refuses, what Back and leaving keep, a new station, a site of several stations, a computer following a shared setup), the Design screen's Keep theirs and what it counts as unsaved, Stations moving a station out of `gumption.jsonc` and publishing it, its sections saying their problems and changes, and Save refusing a station the configuration could not load, and the Design screen keeping to labels, Gumption's own log, its updates (when it looks, again while it runs, where, what the station screen says of a newer version, and that nothing installs during a print), that every tab's contents reach UI Automation, and that every field and list on the screens has a name for a screen reader |
| `tests/Gumption.Core.Tests/Fixtures/two-stores` | the made-up data the tests run on: two stores sharing a facts table, three designs. Nobody's real data |
| `config/` | the starter: a site's configuration, its station, designs, and made-up products in `sample/` that its setup offers. It ships beside `Gumption.exe` as `starter\`, and the first run copies it to `C:\ProgramData\Gumption\` (D7) |
| `LICENSE` | AGPL-3.0, the official text. It ships beside `Gumption.exe` as `LICENSE.txt` |
| `third_party/noto-sans` | Gumption's own fonts (D16): Noto Sans 2.015 Regular and Bold, unhinted and unmodified, and their licence. The build puts them in `fonts\` beside `Gumption.exe`; its README says from where, and why those files |
| `third_party/gs1-syntax-dictionary` | GS1's own list of application identifiers (D35), unmodified, and its licence. The build puts the list inside `Gumption.Core.dll`; its README says from where |
| `third_party/larder-snapshot` | the format of the file Larder makes for a store (D84), and its made-up example, which the tests read. Nothing of it ships; its README says what to do when the format changes |
| `THIRD-PARTY-NOTICES.txt` | every part Gumption ships that others made (.NET, the MVVM Toolkit, Serilog, ZXing.Net, SSH.NET with Bouncy Castle, FluentFTP, Velopack, the WiX Toolset's dialogs in the MSI, Noto Sans, and GS1's list of identifiers): what it is for, its licence and copyright, then each licence word for word. It ships beside `Gumption.exe`, with .NET's and the MVVM Toolkit's own notices in `notices\`, copied from the packages the build uses, and the notices of what Velopack's executables are built from and of WiX's parts of the MSI, which `tools/notices/velopack.ps1` makes from Velopack's source into `third_party/velopack/`. A test holds it to the packages that ship, both ways, Velopack's notices to its version, and Gumption's fonts to the files that ship and their hashes |

The tests use only fonts that ship with Windows, and Gumption's own. Two that come with
Office, Arial Narrow and Franklin Gothic's condensed semibold, are measured as well where they
are installed. A test that needs a server skips without one, except in CI, where a test that
skips fails.
